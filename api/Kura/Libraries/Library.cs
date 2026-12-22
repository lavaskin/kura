using Kura.Data;
using Kura.Folders;
using Kura.Indexing;
using Kura.Models;
using Kura.Search;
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
	private readonly Importer _importer;
	private readonly Tidier _tidier;
	private readonly ITimer _checkThere;
	private readonly SemaphoreSlim _opening = new(1, 1);
	private readonly SemaphoreSlim _changingSettings = new(1, 1);
	private readonly SemaphoreSlim _moving = new(1, 1);
	private readonly CancellationTokenSource _closing = new();
	private readonly Lock _statusLock = new();
	private FolderWatcher? _watcher;
	private LibraryStatus _status = LibraryStatus.Opening;
	private int _disposed;
	private bool _addingCleared;

	public Library(LibraryEntry entry, BackgroundWork work, MediaReader reader, LibraryChanges changes, TimeProvider time, ILoggerFactory loggers)
	{
		Entry = entry;
		Thumbnails = new Thumbnails(Path.Combine(KuraFolder, "thumbnails"));
		Snapshots = new Snapshots(Path.Combine(KuraFolder, "backups"), DatabasePath, time, loggers.CreateLogger<Snapshots>());
		_changes = changes;
		_time = time;
		_logger = loggers.CreateLogger<Library>();
		_watcherLogger = loggers.CreateLogger<FolderWatcher>();
		_indexer = new Indexer(this, work, reader, time, loggers.CreateLogger<Indexer>());
		_importer = new Importer(this, _indexer, time, loggers.CreateLogger<Importer>());
		_tidier = new Tidier(this, time, loggers.CreateLogger<Tidier>());
		_checkThere = time.CreateTimer(_ => CheckStillThere(), null, CheckThereEvery, CheckThereEvery);
	}

	public LibraryEntry Entry { get; }

	public string Root => Entry.Path;

	public string KuraFolder => Path.Combine(Root, KuraFolderName);

	public string DatabasePath => Path.Combine(KuraFolder, "library.db");

	public string AddingFolder => Path.Combine(KuraFolder, "adding");

	public Thumbnails Thumbnails { get; }

	public Snapshots Snapshots { get; }

	public RecentlyDeleted RecentlyDeleted { get; } = new();

	public Unmoved Unmoved => _tidier.Unmoved;

	public bool Tidying => _tidier.Busy;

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

	public string PathOf(string relativePath) => Path.Combine(Root, relativePath);

	public string? FileOnDisk(string? relativePath) =>
		relativePath is not null && PathOf(relativePath) is var path && File.Exists(path) ? path : null;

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

			await Snapshots.MakeDailyIfDueAsync().WaitAsync(closing);
			ClearAdding();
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

	public bool StillThere()
	{
		if (Status.State != LibraryState.Ready)
		{
			return false;
		}

		if (WhyNotThere() is { } gone)
		{
			MarkUnavailable(gone);
			return false;
		}

		return true;
	}

	public void SetProgress(IndexingProgress? progress) => Update(status => status with { Indexing = progress });

	public void ReadAgain(IReadOnlyCollection<string> paths) => _indexer.RequestReadAgain(paths);

	public void RetryIndexing() => _indexer.RetryFailed();

	public void IndexingStarted()
	{
		if (Status.IndexingError is not null)
		{
			Update(status => status with { IndexingError = null });
		}
	}

	public void IndexingFailed(string error) => Update(status => status with { Indexing = null, IndexingError = error });

	public void Import(ImportPlan plan) => _importer.Start(plan);

	public void StartImporting()
	{
		if (Status.ImportError is not null)
		{
			Update(status => status with { ImportError = null });
		}
	}

	public void SetImporting(ImportProgress progress) => Update(status => status with { Importing = progress });

	public void EndImporting(DateTime? finishedAt, string? error) => Update(status => status with
	{
		Importing = null,
		ImportedAt = finishedAt ?? status.ImportedAt,
		ImportError = error,
	});

	public async Task RefreshLevelsAsync(LibraryDb db, CancellationToken cancellation)
	{
		var levels = await PlaceLevels.ReadAsync(db, cancellation);
		var settings = await db.Settings.Select(s => new { s.NestedLevels, s.FallbackCategoryId }).SingleAsync(cancellation);
		Update(status => status with { Levels = levels, NestedLevels = settings.NestedLevels, FallbackCategoryId = settings.FallbackCategoryId });
	}

	public bool Tidy() => _tidier.Tidy();

	public bool UndoTidy() => _tidier.Undo();

	public void ImagesChanged(IEnumerable<int> imageIds)
	{
		if (Status.KeepSorted)
		{
			_tidier.Changed(imageIds);
		}
	}

	public void SetTidying(TidyProgress? progress) => Update(status => status with { Tidying = progress });

	public void StartTidying(TidyProgress progress) => Update(status => status with { Tidying = progress, TidyError = null });

	public void EndTidying(string? error) => Update(status => status with { Tidying = null, TidyError = error ?? status.TidyError });

	public void ClearTidyError()
	{
		if (Status.TidyError is not null)
		{
			Update(status => status with { TidyError = null });
		}
	}

	public void SetUnmoved(int count)
	{
		if (Status.UnmovedCount != count)
		{
			Update(status => status with { UnmovedCount = count });
		}
	}

	public void Tidied(DateTime? at) => Update(status => status with { TidiedAt = Utc(at) });

	public void Moved() => Update(status => status with { MovedAt = _time.GetUtcNow().UtcDateTime });

	public async Task ForgetUnmovedGoneAsync(LibraryDb db, CancellationToken cancellation)
	{
		var unmoved = Unmoved.List();
		if (unmoved.Count == 0)
		{
			return;
		}

		var ids = unmoved.Select(file => file.FileId).ToList();
		var paths = await db.Files
			.Where(f => ids.Contains(f.FileId) && !f.Missing)
			.ToDictionaryAsync(f => f.FileId, f => f.Path, cancellation);
		Unmoved.ForgetGone(unmoved, paths);
		SetUnmoved(Unmoved.Count);
	}

	public async Task SetRatingsAsync(bool ratings, CancellationToken cancellation)
	{
		await _changingSettings.WaitAsync(cancellation);
		try
		{
			await using var db = OpenDb();
			await db.Settings.ExecuteUpdateAsync(set => set.SetProperty(s => s.Ratings, ratings), cancellation);
			Update(status => status with { Ratings = ratings });
		}
		finally
		{
			_changingSettings.Release();
		}
	}

	public async Task SetKeepSortedAsync(bool keepSorted, CancellationToken cancellation)
	{
		await _changingSettings.WaitAsync(cancellation);
		try
		{
			await using var db = OpenDb();
			await db.Settings.ExecuteUpdateAsync(set => set.SetProperty(s => s.KeepSorted, keepSorted), cancellation);
			Update(status => status with { KeepSorted = keepSorted });
		}
		finally
		{
			_changingSettings.Release();
		}
	}

	public async Task<T> OneMoveAtATimeAsync<T>(Func<Task<T>> work, CancellationToken cancellation)
	{
		await _moving.WaitAsync(cancellation);
		try
		{
			return await work();
		}
		finally
		{
			_moving.Release();
		}
	}

	public async Task OneMoveAtATimeAsync(Func<Task> work, CancellationToken cancellation)
	{
		await _moving.WaitAsync(cancellation);
		try
		{
			await work();
		}
		finally
		{
			_moving.Release();
		}
	}

	public Task RefreshAsync(LibraryDb db, CancellationToken cancellation) => CountAsync(db, null, cancellation);

	public Task RefreshAfterPassAsync(LibraryDb db, CancellationToken cancellation) =>
		CountAsync(db, _time.GetUtcNow().UtcDateTime, cancellation);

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
			await Snapshots.DisposeAsync();
			_watcher?.Dispose();
			await _importer.DisposeAsync();
			await _tidier.DisposeAsync();
			await _indexer.DisposeAsync();
			SqliteConnection.ClearPool(new SqliteConnection(LibraryDb.ConnectionString(DatabasePath)));
		}
		finally
		{
			_opening.Release();
		}
	}

	private static DateTime? Utc(DateTime? at) => at is { } time ? DateTime.SpecifyKind(time, DateTimeKind.Utc) : null;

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
			var settings = await db.Settings.AsNoTracking().SingleAsync(cancellation);
			Update(status => status with
			{
				Ratings = settings.Ratings,
				KeepSorted = settings.KeepSorted,
				TidiedAt = Utc(settings.LastTidyAt),
				ImportedAt = Utc(settings.LastImportAt),
			});
			await RefreshLevelsAsync(db, cancellation);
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

	private void ClearAdding()
	{
		if (_addingCleared)
		{
			return;
		}

		_addingCleared = true;
		try
		{
			if (Directory.Exists(AddingFolder))
			{
				Directory.Delete(AddingFolder, recursive: true);
			}
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			_logger.LogWarning(e, "Couldn't clear the files left half-added in {Folder}", AddingFolder);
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
			_ = Snapshots.MakeDailyIfDueAsync();
		}
	}

	private async Task CountAsync(LibraryDb db, DateTime? indexedAt, CancellationToken cancellation)
	{
		var shown = db.Images.Where(i => i.Files.Any(f => !f.Missing));
		int images = await shown.CountAsync(cancellation);
		int newest = await shown.MaxAsync(i => (int?)i.ImageId, cancellation) ?? 0;
		var unreadable = await db.Files
			.Where(f => f.Problem != null)
			.GroupBy(f => f.Ignored)
			.Select(g => new { Ignored = g.Key, Count = g.Count() })
			.ToDictionaryAsync(g => g.Ignored, g => g.Count, cancellation);
		int duplicates = await db.Images.CountAsync(ImageFilters.DuplicateNotKept, cancellation);
		await ForgetUnmovedGoneAsync(db, cancellation);
		Update(status => status with
		{
			ImageCount = images,
			UnreadableCount = unreadable.GetValueOrDefault(false),
			IgnoredCount = unreadable.GetValueOrDefault(true),
			DuplicateCount = duplicates,
			NewestImageId = newest,
			IndexedAt = indexedAt ?? status.IndexedAt,
		});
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
