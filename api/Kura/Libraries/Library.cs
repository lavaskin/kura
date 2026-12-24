using Kura.Data;
using Kura.Folders;
using Kura.Http;
using Kura.Indexing;
using Kura.Models;
using Kura.Search;
using Kura.Suggestions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;

namespace Kura.Libraries;

public enum TidyStart
{
	Started,
	Importing,
	Busy,
}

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
	private readonly Suggester _suggester;
	private readonly ITimer _checkThere;
	private readonly SemaphoreSlim _opening = new(1, 1);
	private readonly SemaphoreSlim _changingSettings = new(1, 1);
	private readonly SemaphoreSlim _moving = new(1, 1);
	private readonly SemaphoreSlim _counting = new(1, 1);
	private readonly SemaphoreSlim _operations = new(1, 1);
	private readonly CancellationTokenSource _closing = new();
	private readonly Lock _statusLock = new();
	private readonly Lock _dbLock = new();
	private readonly Lock _operationsLock = new();
	private FolderWatcher? _watcher;
	private LibraryStatus _status = LibraryStatus.Opening;
	private int _disposed;
	private bool _addingCleared;
	private bool _forgetTidy;
	private int _startingImports;
	private int _dbsOpen;
	private bool _closedForRestore;
	private TaskCompletionSource? _dbsClosed;

	public Library(LibraryEntry entry, BackgroundWork work, MediaReader reader, Danbooru danbooru, LibraryChanges changes, TimeProvider time, ILoggerFactory loggers)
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
		_suggester = new Suggester(this, danbooru, time, loggers.CreateLogger<Suggester>());
		_checkThere = time.CreateTimer(_ => CheckThereEveryFewSeconds(), null, CheckThereEvery, CheckThereEvery);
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

	public bool Importing
	{
		get
		{
			lock (_operationsLock)
			{
				return _startingImports > 0 || _importer.Busy;
			}
		}
	}

	public bool IsSortingCategory(int categoryId)
	{
		var tidy = Status.Tidy;
		return tidy.Levels.Contains(categoryId) || tidy.FallbackCategoryId == categoryId;
	}

	public async Task<bool> TryBeginImportAsync(CancellationToken cancellation)
	{
		await _operations.WaitAsync(cancellation);
		try
		{
			lock (_operationsLock)
			{
				if (_tidier.Busy)
				{
					return false;
				}

				_startingImports++;
				return true;
			}
		}
		finally
		{
			_operations.Release();
		}
	}

	public async Task<T> CoordinateAsync<T>(Func<Task<T>> work, CancellationToken cancellation)
	{
		await _operations.WaitAsync(cancellation);
		try
		{
			return await work();
		}
		finally
		{
			_operations.Release();
		}
	}

	public async Task CoordinateAsync(Func<Task> work, CancellationToken cancellation)
	{
		await _operations.WaitAsync(cancellation);
		try
		{
			await work();
		}
		finally
		{
			_operations.Release();
		}
	}

	public void EndImport()
	{
		lock (_operationsLock)
		{
			_startingImports--;
		}
	}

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

	public LibraryDb OpenDb()
	{
		lock (_dbLock)
		{
			if (_closedForRestore)
			{
				throw RefusedException.Conflict("Couldn't finish that: kura restored a snapshot of the library meanwhile. Try again.");
			}

			_dbsOpen++;
		}

		return LibraryDb.Open(DatabasePath, DbClosed);
	}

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

	public void Restored(DateTime at)
	{
		_forgetTidy = true;
		Update(status => status with { RestoredAt = at });
	}

	public async Task CloseForRestoreAsync()
	{
		Update(status => status with { State = LibraryState.Opening, Reason = null, Indexing = status.Indexing with { Progress = null } });
		await DisposeAsync();
		Task closed;
		lock (_dbLock)
		{
			_closedForRestore = true;
			closed = _dbsOpen == 0 ? Task.CompletedTask : (_dbsClosed = new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
		}

		await closed;
		ClearPool();
	}

	public void MarkUnavailable(string reason)
	{
		_logger.LogWarning("The library at {Root} is unavailable: {Reason}", Root, reason);
		Unavailable(reason);
	}

	public bool CheckStillThere()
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

	public void SetProgress(IndexingProgress? progress) => Update(status => status with { Indexing = status.Indexing with { Progress = progress } });

	public void ReadAgain(IReadOnlyCollection<string> paths) => _indexer.RequestReadAgain(paths);

	public void RetryIndexing() => _indexer.RetryFailed();

	public void ClearIndexingError() => Update(status => status with { Indexing = status.Indexing with { Error = null } });

	public void EndIndexing(string? error) => Update(status => status with
	{
		Indexing = status.Indexing with { Progress = null, Error = error ?? status.Indexing.Error },
	});

	public void Import(ImportPlan plan) => _importer.Start(plan);

	public void StartImporting(ImportProgress progress) =>
		Update(status => status with { Import = status.Import with { Progress = progress, Error = null } });

	public void ClearImportError() => Update(status => status with { Import = status.Import with { Error = null } });

	public void SetImporting(ImportProgress progress) => Update(status => status with { Import = status.Import with { Progress = progress } });

	public void FinishImportPass(DateTime? finishedAt, string? error, ImportProgress next) => Update(status => status with
	{
		Import = status.Import with
		{
			Progress = next,
			ImportedAt = finishedAt ?? status.Import.ImportedAt,
			Error = error ?? status.Import.Error,
		},
	});

	public void EndImporting(DateTime? finishedAt, string? error) => Update(status => status with
	{
		Import = status.Import with
		{
			Progress = null,
			ImportedAt = finishedAt ?? status.Import.ImportedAt,
			Error = error ?? status.Import.Error,
		},
	});

	public async Task RefreshLevelsAsync(LibraryDb db, CancellationToken cancellation)
	{
		var levels = await PlaceLevels.ReadAsync(db, cancellation);
		var settings = await db.Settings.Select(s => new { s.NestedLevels, s.FallbackCategoryId }).SingleAsync(cancellation);
		Update(status => status with
		{
			Tidy = status.Tidy with { Levels = levels, NestedLevels = settings.NestedLevels, FallbackCategoryId = settings.FallbackCategoryId },
		});
	}

	public async Task<TidyStart> StartTidyAsync(bool undo, CancellationToken cancellation)
	{
		await _operations.WaitAsync(cancellation);
		try
		{
			lock (_operationsLock)
			{
				if (_startingImports > 0 || _importer.Busy)
				{
					return TidyStart.Importing;
				}

				return (undo ? _tidier.Undo() : _tidier.Tidy()) ? TidyStart.Started : TidyStart.Busy;
			}
		}
		finally
		{
			_operations.Release();
		}
	}

	public void LookUp() => _suggester.Start(asked: true);

	public void LookUpIfAutomatic()
	{
		if (Status is { State: LibraryState.Ready, LookUp.Automatically: true })
		{
			_suggester.Start(asked: false);
		}
	}

	public void SetLookingUp(LookUpProgress progress) => Update(status => status with { LookUp = status.LookUp with { Progress = progress } });

	public void ClearLookUpError() => Update(status => status with { LookUp = status.LookUp with { Error = null } });

	public void EndLookingUp(LookUpResult? result, string? error) => Update(status => status with
	{
		LookUp = status.LookUp with
		{
			Progress = null,
			Last = result ?? status.LookUp.Last,
			Error = error ?? status.LookUp.Error,
		},
	});

	public async Task SetLookUpAsync(LookUpFrom? from, bool? automatically, CancellationToken cancellation)
	{
		await ChangeSettingAsync(
			set =>
			{
				if (from is { } images)
				{
					set.SetProperty(s => s.LookUpFrom, images);
				}

				if (automatically is { } on)
				{
					set.SetProperty(s => s.LookUpAutomatically, on);
				}
			},
			status => status with
			{
				LookUp = status.LookUp with
				{
					From = from ?? status.LookUp.From,
					Automatically = automatically ?? status.LookUp.Automatically,
				},
			},
			false,
			cancellation);
		LookUpIfAutomatic();
	}

	public Task SetSuggestExistingOnlyAsync(bool existingOnly, CancellationToken cancellation) => ChangeSettingAsync(
		set => set.SetProperty(s => s.SuggestExistingOnly, existingOnly),
		status => status with { LookUp = status.LookUp with { SuggestExistingOnly = existingOnly } },
		false,
		cancellation);

	public void ImagesChanged(IEnumerable<int> imageIds)
	{
		if (Status.Tidy.KeepSorted)
		{
			_tidier.Changed(imageIds);
		}
	}

	public void SetTidying(TidyProgress? progress) => Update(status => status with { Tidy = status.Tidy with { Progress = progress } });

	public void StartTidying(TidyProgress progress) => Update(status => status with { Tidy = status.Tidy with { Progress = progress, Error = null } });

	public void EndTidying(string? error) => Update(status => status with
	{
		Tidy = status.Tidy with { Progress = null, Error = error ?? status.Tidy.Error },
	});

	public void ClearTidyError() => Update(status => status with { Tidy = status.Tidy with { Error = null } });

	public void KeepSortedFailed(string error) => Update(status => status with { Tidy = status.Tidy with { Error = error } });

	public void SetUnmoved(int count) => Update(status => status with { Tidy = status.Tidy with { UnmovedCount = count } });

	public void Tidied(DateTime? at) => Update(status => status with { Tidy = status.Tidy with { TidiedAt = Utc(at) } });

	public void Moved() => Update(status => status with { Tidy = status.Tidy with { MovedAt = _time.GetUtcNow().UtcDateTime } });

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

	public Task SetRatingsAsync(bool ratings, CancellationToken cancellation) =>
		ChangeSettingAsync(set => set.SetProperty(s => s.Ratings, ratings), status => status with { Ratings = ratings }, false, cancellation);

	public Task SetKeepSortedAsync(bool keepSorted, CancellationToken cancellation) =>
		ChangeSettingAsync(set => set.SetProperty(s => s.KeepSorted, keepSorted), status => status with { Tidy = status.Tidy with { KeepSorted = keepSorted } }, false, cancellation);

	public Task SetSimilarAlikeAsync(int alike, CancellationToken cancellation) =>
		ChangeSettingAsync(set => set.SetProperty(s => s.SimilarAlike, alike), status => status with { SimilarAlike = alike }, true, cancellation);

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
			await _suggester.DisposeAsync();
			await _indexer.DisposeAsync();
			ClearPool();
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
			ClearPool();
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
			if (_forgetTidy)
			{
				await ForgetTidyAsync(db, cancellation);
				_forgetTidy = false;
			}

			var settings = await db.Settings.AsNoTracking().SingleAsync(cancellation);
			Update(status => status with
			{
				Ratings = settings.Ratings,
				SimilarAlike = settings.SimilarAlike,
				Import = status.Import with { ImportedAt = Utc(settings.LastImportAt) },
				Tidy = status.Tidy with { KeepSorted = settings.KeepSorted, TidiedAt = Utc(settings.LastTidyAt) },
				LookUp = status.LookUp with
				{
					From = settings.LookUpFrom,
					Automatically = settings.LookUpAutomatically,
					SuggestExistingOnly = settings.SuggestExistingOnly,
				},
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

	private static async Task ForgetTidyAsync(LibraryDb db, CancellationToken cancellation)
	{
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		await db.TidyMoves.ExecuteDeleteAsync(cancellation);
		await db.TidyFolders.ExecuteDeleteAsync(cancellation);
		await db.Settings.ExecuteUpdateAsync(set => set.SetProperty(s => s.KeepSorted, false).SetProperty(s => s.LastTidyAt, (DateTime?)null), cancellation);
		await transaction.CommitAsync(cancellation);
	}

	private void DbClosed()
	{
		lock (_dbLock)
		{
			if (--_dbsOpen == 0)
			{
				_dbsClosed?.TrySetResult();
			}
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

	private void CheckThereEveryFewSeconds()
	{
		if (CheckStillThere())
		{
			_ = Snapshots.MakeDailyIfDueAsync();
		}
	}

	private async Task ChangeSettingAsync(
		Action<UpdateSettersBuilder<LibrarySettings>> setting,
		Func<LibraryStatus, LibraryStatus> change,
		bool recount,
		CancellationToken cancellation)
	{
		await _changingSettings.WaitAsync(cancellation);
		try
		{
			await using var db = OpenDb();
			await db.Settings.ExecuteUpdateAsync(setting, cancellation);
			Update(change);
			if (recount)
			{
				await RefreshAsync(db, cancellation);
			}
		}
		finally
		{
			_changingSettings.Release();
		}
	}

	private async Task CountAsync(LibraryDb db, DateTime? indexedAt, CancellationToken cancellation)
	{
		await _counting.WaitAsync(cancellation);
		try
		{
			await using var transaction = db.Database.CurrentTransaction is null
				? await db.BeginReadTransactionAsync(cancellation)
				: null;
			var shown = db.Images.Where(i => i.Files.Any(f => !f.Missing));
			int images = await shown.CountAsync(cancellation);
			int newest = await shown.MaxAsync(i => (int?)i.ImageId, cancellation) ?? 0;
			var unreadable = await db.Files
				.Where(f => f.Problem != null)
				.GroupBy(f => f.Ignored)
				.Select(g => new { Ignored = g.Key, Count = g.Count() })
				.ToDictionaryAsync(g => g.Ignored, g => g.Count, cancellation);
			int duplicates = await db.Images.CountAsync(ImageFilters.DuplicateNotKept, cancellation);
			int similar = await db.SimilarPairs.CountAsync(SimilarImages.Shown(Status.SimilarAlike), cancellation);
			await ForgetUnmovedGoneAsync(db, cancellation);
			Update(status => status with
			{
				Counts = new LibraryCounts(
					images,
					unreadable.GetValueOrDefault(false),
					unreadable.GetValueOrDefault(true),
					duplicates,
					similar,
					newest),
				Indexing = status.Indexing with { IndexedAt = indexedAt ?? status.Indexing.IndexedAt },
			});
		}
		finally
		{
			_counting.Release();
		}
	}

	private void ClearPool() => SqliteConnection.ClearPool(new SqliteConnection(LibraryDb.ConnectionString(DatabasePath)));

	private LibraryStatus Unavailable(string reason)
	{
		ClearPool();
		return Update(status => status with { State = LibraryState.Unavailable, Reason = reason, Indexing = status.Indexing with { Progress = null } });
	}

	private LibraryStatus Update(Func<LibraryStatus, LibraryStatus> change)
	{
		LibraryStatus updated;
		lock (_statusLock)
		{
			updated = change(_status);
			if (updated == _status)
			{
				return updated;
			}

			_status = updated;
		}

		_changes.Notify();
		return updated;
	}
}
