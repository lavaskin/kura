using Kura.Data;
using Kura.Indexing;
using Kura.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Kura.Libraries;

public sealed class Library : IAsyncDisposable
{
	public const string KuraFolderName = ".kura";

	private static readonly TimeSpan CheckThereEvery = TimeSpan.FromSeconds(2);

	private readonly LibraryChanges _changes;
	private readonly TimeProvider _time;
	private readonly ILogger<Library> _logger;
	private readonly ILogger<FolderWatcher> _watcherLogger;
	private readonly Indexer _indexer;
	private readonly ITimer _checkThere;
	private readonly SemaphoreSlim _opening = new(1, 1);
	private readonly CancellationTokenSource _closing = new();
	private readonly Lock _statusLock = new();
	private readonly Lock _snapshotLock = new();
	private FolderWatcher? _watcher;
	private LibraryStatus _status = LibraryStatus.Opening;
	private DateOnly? _snapshotDay;
	private Task _snapshotting = Task.CompletedTask;
	private int _disposed;

	public Library(LibraryEntry entry, BackgroundWork work, MediaReader reader, LibraryChanges changes, TimeProvider time, ILoggerFactory loggers)
	{
		Entry = entry;
		Thumbnails = new Thumbnails(Path.Combine(KuraFolder, "thumbnails"));
		Snapshots = new Snapshots(Path.Combine(KuraFolder, "backups"), DatabasePath, loggers.CreateLogger<Snapshots>());
		_changes = changes;
		_time = time;
		_logger = loggers.CreateLogger<Library>();
		_watcherLogger = loggers.CreateLogger<FolderWatcher>();
		_indexer = new Indexer(this, work, reader, time, loggers.CreateLogger<Indexer>());
		_checkThere = time.CreateTimer(_ => CheckStillThere(), null, CheckThereEvery, CheckThereEvery);
	}

	public LibraryEntry Entry { get; }

	public string Root => Entry.Path;

	public string KuraFolder => Path.Combine(Root, KuraFolderName);

	public string DatabasePath => Path.Combine(KuraFolder, "library.db");

	public Thumbnails Thumbnails { get; }

	public Snapshots Snapshots { get; }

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

	public string? WhyNotThere() =>
		!Directory.Exists(Root) ? $"there's no folder at {Root} any more."
		: !File.Exists(DatabasePath) ? $"there's no {KuraFolderName} folder in {Root} any more."
		: null;

	public async Task<LibraryStatus> OpenAsync(bool create = false)
	{
		var closing = _closing.Token;
		try
		{
			await _opening.WaitAsync(closing);
		}
		catch (OperationCanceledException)
		{
			return Status;
		}

		try
		{
			if (closing.IsCancellationRequested || Status.State == LibraryState.Ready)
			{
				return Status;
			}

			Update(status => status with { State = LibraryState.Opening, Reason = null });
			if ((create ? FolderGone() : WhyNotThere()) is { } gone)
			{
				return Unavailable(gone);
			}

			if (await OpenDatabaseAsync(closing) is { } broken)
			{
				return Unavailable(broken);
			}

			await SnapshotIfDue();
			if (StartWatching() is { } unwatched)
			{
				return Unavailable(unwatched);
			}

			_indexer.Start();
			Update(status => status with { State = LibraryState.Ready });
			_indexer.RequestFullPass();
			return Status;
		}
		catch (OperationCanceledException) when (closing.IsCancellationRequested)
		{
			return Status;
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

		await _closing.CancelAsync();
		await _opening.WaitAsync();
		try
		{
			await _checkThere.DisposeAsync();
			Task snapshotting;
			lock (_snapshotLock)
			{
				snapshotting = _snapshotting;
			}

			await snapshotting;
			_watcher?.Dispose();
			await _indexer.DisposeAsync();
			SqliteConnection.ClearPool(new SqliteConnection(LibraryDb.ConnectionString(DatabasePath)));
		}
		finally
		{
			_opening.Release();
		}
	}

	private string? FolderGone() => Directory.Exists(Root) ? null : $"there's no folder at {Root} any more.";

	private async Task<string?> OpenDatabaseAsync(CancellationToken cancellation)
	{
		try
		{
			bool existed = File.Exists(DatabasePath);
			Directory.CreateDirectory(Thumbnails.Folder);
			await using var db = OpenDb();
			if (existed
				&& (await db.Database.GetPendingMigrationsAsync(cancellation)).FirstOrDefault() is { } migration
				&& await SnapshotBeforeAsync(migration, cancellation) is { } unsaved)
			{
				return unsaved;
			}

			await db.Database.MigrateAsync(cancellation);
			await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", cancellation);
			await RefreshAsync(db, cancellation);
			return null;
		}
		catch (Exception e) when (e is UnauthorizedAccessException or IOException)
		{
			_logger.LogError(e, "Couldn't write to the .kura folder of the library at {Root}", Root);
			return $"kura can't write to its {KuraFolderName} folder in {Root}.";
		}
		catch (Exception e) when (e is not OperationCanceledException)
		{
			_logger.LogError(e, "Couldn't open the database of the library at {Root}", Root);
			return $"the database in its {KuraFolderName} folder couldn't be opened.";
		}
	}

	private async Task<string?> SnapshotBeforeAsync(string migration, CancellationToken cancellation)
	{
		try
		{
			await Snapshots.MakeBeforeMigrationAsync(migration, cancellation);
			return null;
		}
		catch (Exception e) when (e is not OperationCanceledException)
		{
			_logger.LogError(e, "Couldn't snapshot the database of the library at {Root} before the migration {Migration}", Root, migration);
			return $"kura couldn't make a snapshot of its database in {Snapshots.Folder} before upgrading it, so it hasn't upgraded it.";
		}
	}

	private Task SnapshotIfDue()
	{
		var today = DateOnly.FromDateTime(_time.GetLocalNow().DateTime);
		lock (_snapshotLock)
		{
			if (_snapshotDay != today && _snapshotting.IsCompleted && !_closing.IsCancellationRequested)
			{
				_snapshotDay = today;
				_snapshotting = Task.Run(() => SnapshotDailyAsync(today));
			}

			return _snapshotting;
		}
	}

	private async Task SnapshotDailyAsync(DateOnly day)
	{
		try
		{
			if (!Snapshots.HasDaily(day))
			{
				await Snapshots.MakeDailyAsync(day, _closing.Token);
			}
		}
		catch (OperationCanceledException) when (_closing.IsCancellationRequested)
		{
		}
		catch (Exception e)
		{
			_logger.LogError(e, "Couldn't make the daily snapshot of the library at {Root}", Root);
		}
	}

	private string? StartWatching()
	{
		_watcher?.Dispose();
		_watcher = null;
		try
		{
			_watcher = new FolderWatcher(Root, _indexer, _time, _watcherLogger);
			_watcher.Start();
			return null;
		}
		catch (Exception e) when (e is IOException or ArgumentException)
		{
			_logger.LogError(e, "Couldn't watch the library at {Root} for changes", Root);
			_watcher?.Dispose();
			_watcher = null;
			return "kura couldn't watch it for changes. The system's limit on folders watched at once may have been reached.";
		}
	}

	private void CheckStillThere()
	{
		if (Status.State != LibraryState.Ready)
		{
			return;
		}

		if (WhyNotThere() is { } reason)
		{
			MarkUnavailable(reason);
		}
		else
		{
			_ = SnapshotIfDue();
		}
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
