using Kura.Data;
using Kura.Indexing;
using Kura.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Kura.Libraries;

public sealed class Library : IAsyncDisposable
{
	public const string KuraFolderName = ".kura";

	private readonly LibraryChanges _changes;
	private readonly TimeProvider _time;
	private readonly ILogger<Library> _logger;
	private readonly ILogger<FolderWatcher> _watcherLogger;
	private readonly Indexer _indexer;
	private readonly SemaphoreSlim _opening = new(1, 1);
	private readonly Lock _statusLock = new();
	private FolderWatcher? _watcher;
	private LibraryStatus _status = LibraryStatus.Opening;
	private int _disposed;

	public Library(LibraryEntry entry, BackgroundWork work, MediaReader reader, LibraryChanges changes, TimeProvider time, ILoggerFactory loggers)
	{
		Entry = entry;
		Thumbnails = new Thumbnails(Path.Combine(KuraFolder, "thumbnails"));
		_changes = changes;
		_time = time;
		_logger = loggers.CreateLogger<Library>();
		_watcherLogger = loggers.CreateLogger<FolderWatcher>();
		_indexer = new Indexer(this, work, reader, time, loggers.CreateLogger<Indexer>());
	}

	public LibraryEntry Entry { get; }

	public string Root => Entry.Path;

	public string KuraFolder => Path.Combine(Root, KuraFolderName);

	public string DatabasePath => Path.Combine(KuraFolder, "library.db");

	public Thumbnails Thumbnails { get; }

	public LibraryStatus Status
	{
		get
		{
			lock (_statusLock)
			{
				return _status;
			}
		}
	}

	public LibraryDb OpenDb() => LibraryDb.Open(DatabasePath);

	public async Task<LibraryStatus> OpenAsync(CancellationToken cancellation)
	{
		await _opening.WaitAsync(cancellation);
		try
		{
			if (Status.State == LibraryState.Ready)
			{
				return Status;
			}

			Update(status => status with { State = LibraryState.Opening, Reason = null });
			if (!Directory.Exists(Root))
			{
				return Unavailable($"there's no folder at {Root} any more.");
			}

			Directory.CreateDirectory(Thumbnails.Folder);
			await using (var db = OpenDb())
			{
				await db.Database.MigrateAsync(cancellation);
				await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", cancellation);
				await RefreshAsync(db, cancellation);
			}

			if (Volatile.Read(ref _disposed) == 1)
			{
				return Status;
			}

			_watcher?.Dispose();
			_watcher = new FolderWatcher(Root, _indexer, _time, _watcherLogger);
			_watcher.Start();
			_indexer.Start();
			Update(status => status with { State = LibraryState.Ready });
			_indexer.RequestFullPass();
			return Status;
		}
		catch (Exception e) when (e is not OperationCanceledException)
		{
			_logger.LogError(e, "Couldn't open the library at {Root}", Root);
			return Unavailable(e is UnauthorizedAccessException or IOException
				? $"kura can't write to its .kura folder in {Root}."
				: "the database in its .kura folder couldn't be opened.");
		}
		finally
		{
			_opening.Release();
		}
	}

	public void MarkUnavailable(string reason)
	{
		_logger.LogWarning("The library at {Root} is unavailable: {Reason}", Root, reason);
		Unavailable(reason);
	}

	public void SetProgress(IndexingProgress? progress) => Update(status => status with { Indexing = progress });

	public async Task RefreshAsync(LibraryDb db, CancellationToken cancellation)
	{
		var shown = db.Images.Where(i => i.Files.Any(f => !f.Missing));
		int images = await shown.CountAsync(cancellation);
		int newest = await shown.MaxAsync(i => (int?)i.ImageId, cancellation) ?? 0;
		int unreadable = await db.Files.CountAsync(f => f.Problem != null, cancellation);
		Update(status => status with { ImageCount = images, UnreadableCount = unreadable, NewestImageId = newest });
	}

	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) == 1)
		{
			return;
		}

		_watcher?.Dispose();
		await _indexer.DisposeAsync();
		SqliteConnection.ClearPool(new SqliteConnection(LibraryDb.ConnectionString(DatabasePath)));
	}

	private LibraryStatus Unavailable(string reason) =>
		Update(status => status with { State = LibraryState.Unavailable, Reason = reason, Indexing = null });

	private LibraryStatus Update(Func<LibraryStatus, LibraryStatus> change)
	{
		LibraryStatus updated;
		lock (_statusLock)
		{
			updated = _status = change(_status);
		}

		_changes.Notify();
		return updated;
	}
}
