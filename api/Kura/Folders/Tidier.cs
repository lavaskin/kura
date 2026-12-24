using Kura.Data;
using Kura.Desktop;
using Kura.Libraries;
using Microsoft.EntityFrameworkCore;

namespace Kura.Folders;

public sealed class Tidier(Library library, TimeProvider time, ILogger<Tidier> logger) : IAsyncDisposable
{
	public static readonly TimeSpan KeepSortedAfter = TimeSpan.FromSeconds(3);

	private const int Batch = 100;

	private readonly CancellationTokenSource _stop = new();
	private readonly SemaphoreSlim _wake = new(0);
	private readonly Lock _requests = new();
	private readonly Queue<Job> _jobs = new();
	private readonly Dictionary<int, long> _changed = [];
	private Job? _running;
	private ITimer? _settle;
	private bool _settling;
	private bool _keepSortedFailed;
	private Task? _loop;

	private enum Job
	{
		Tidy,
		Undo,
	}

	private sealed class Record(DateTime at, bool replacing)
	{
		public DateTime At { get; } = at;

		public bool Replacing { get; set; } = replacing;
	}

	public Unmoved Unmoved { get; } = new();

	public bool Busy
	{
		get
		{
			lock (_requests)
			{
				return _running is not null || _jobs.Count > 0;
			}
		}
	}

	public bool Tidy() => Request(Job.Tidy);

	public bool Undo() => Request(Job.Undo);

	public void Changed(IEnumerable<int> imageIds)
	{
		lock (_requests)
		{
			if (_stop.IsCancellationRequested)
			{
				return;
			}

			long now = time.GetTimestamp();
			foreach (int imageId in imageIds)
			{
				_changed[imageId] = now;
			}

			if (_changed.Count > 0 && !_settling)
			{
				SettleIn(KeepSortedAfter);
			}
		}
	}

	public async ValueTask DisposeAsync()
	{
		await _stop.CancelAsync();
		if (_settle is not null)
		{
			await _settle.DisposeAsync();
		}

		if (_loop is not null)
		{
			await _loop;
		}

		_stop.Dispose();
	}

	private bool Request(Job job)
	{
		lock (_requests)
		{
			if (_running is not null || _jobs.Count > 0 || _stop.IsCancellationRequested)
			{
				return false;
			}

			_jobs.Enqueue(job);
			_keepSortedFailed = false;
			library.StartTidying(new TidyProgress(0, 0, job == Job.Undo));
			Wake();
			return true;
		}
	}

	private void Wake()
	{
		_loop ??= Task.Run(() => LoopAsync(_stop.Token));
		_wake.Release();
	}

	private void SettleIn(TimeSpan due)
	{
		_settle ??= time.CreateTimer(_ => Settled(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
		_settle.Change(due > TimeSpan.Zero ? due : TimeSpan.Zero, Timeout.InfiniteTimeSpan);
		_settling = true;
	}

	private void Settled()
	{
		lock (_requests)
		{
			_settling = false;
			if (!_stop.IsCancellationRequested)
			{
				Wake();
			}
		}
	}

	private List<int> TakeSettled()
	{
		var settled = _changed.Where(changed => time.GetElapsedTime(changed.Value) >= KeepSortedAfter).Select(changed => changed.Key).ToList();
		foreach (int imageId in settled)
		{
			_changed.Remove(imageId);
		}

		if (_changed.Count > 0 && !_settling)
		{
			SettleIn(KeepSortedAfter - time.GetElapsedTime(_changed.Values.Min()));
		}

		return settled;
	}

	private async Task LoopAsync(CancellationToken cancellation)
	{
		while (!cancellation.IsCancellationRequested)
		{
			try
			{
				await _wake.WaitAsync(cancellation);
				lock (_requests)
				{
					_running = _jobs.TryDequeue(out var job) ? job : (Job?)null;
				}

				if (_running is Job.Tidy)
				{
					await TidyAsync(cancellation);
				}
				else if (_running is Job.Undo)
				{
					await UndoAsync(cancellation);
				}

				EndJob();
				List<int> settled;
				lock (_requests)
				{
					settled = TakeSettled();
				}

				if (settled.Count > 0)
				{
					await KeepSortedAsync(settled, cancellation);
				}
			}
			catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
			{
				return;
			}
			catch (Exception e) when (!cancellation.IsCancellationRequested)
			{
				logger.LogError(e, "Tidying the library at {Root} failed", library.Root);
				await FailedAsync(e);
			}
			catch (Exception e)
			{
				logger.LogWarning(e, "Tidying the library at {Root} failed while it was stopping", library.Root);
				return;
			}
			finally
			{
				EndJob();
			}
		}
	}

	private void EndJob(string? error = null)
	{
		lock (_requests)
		{
			if (_running is not null)
			{
				_running = null;
				library.EndTidying(error);
			}
		}
	}

	private async Task FailedAsync(Exception failure)
	{
		Job? job;
		lock (_requests)
		{
			job = _running;
		}

		if (!library.CheckStillThere())
		{
			EndJob();
			return;
		}

		if (job is null)
		{
			KeepSortedFailed(failure);
			return;
		}

		if (job is Job.Tidy)
		{
			await RefreshTidiedAsync();
		}

		EndJob(job is Job.Tidy ? BackgroundFailures.Tidying(failure) : BackgroundFailures.Undoing(failure));
	}

	private void KeepSortedFailed(Exception failure)
	{
		lock (_requests)
		{
			bool showingAJobsFailure = library.Status.Tidy.Error is not null && !_keepSortedFailed;
			if (_jobs.Count > 0 || showingAJobsFailure)
			{
				return;
			}

			_keepSortedFailed = true;
			library.KeepSortedFailed(BackgroundFailures.KeepingSorted(failure));
		}
	}

	private async Task RefreshTidiedAsync()
	{
		try
		{
			await using var db = library.OpenDb();
			library.Tidied(await db.Settings.Select(s => s.LastTidyAt).SingleAsync(CancellationToken.None));
		}
		catch (Exception e)
		{
			logger.LogWarning(e, "Couldn't read when the library at {Root} was last tidied after its Tidy failed", library.Root);
		}
	}

	private async Task<Places?> PlacesAsync(CancellationToken cancellation)
	{
		await using var db = library.OpenDb();
		return await Places.LoadAsync(db, cancellation);
	}

	private async Task TidyAsync(CancellationToken cancellation)
	{
		var at = time.GetUtcNow().UtcDateTime;
		if (await PlacesAsync(cancellation) is not { } places)
		{
			return;
		}

		var moves = places.Moves();
		var record = await StartAsync(at, Unmoved.OnlyRetries(moves), cancellation);
		await library.SetKeepSortedAsync(true, cancellation);
		Unmoved.Clear();
		library.SetUnmoved(0);
		library.SetTidying(new TidyProgress(0, moves.Count, false));
		var moved = await MoveAsync(moves, places.Imported.GivesInbox, record, done => library.SetTidying(new TidyProgress(done, moves.Count, false)), cancellation);
		logger.LogInformation(
			"Tidied the library at {Root}: moved {Moved} of {Planned} files, and couldn't move {Unmoved}",
			library.Root,
			moved,
			moves.Count,
			Unmoved.Count);
		await using var after = library.OpenDb();
		library.Tidied(await after.Settings.Select(s => s.LastTidyAt).SingleAsync(cancellation));
	}

	private async Task<Record> StartAsync(DateTime at, bool retrying, CancellationToken cancellation)
	{
		await using var db = library.OpenDb();
		if (await db.Settings.Select(s => s.LastTidyAt).SingleAsync(cancellation) is not null)
		{
			return new Record(at, replacing: !retrying);
		}

		await db.Settings.ExecuteUpdateAsync(set => set.SetProperty(s => s.LastTidyAt, at), cancellation);
		return new Record(at, replacing: false);
	}

	private static async Task ForgetLastAsync(LibraryDb db, DateTime? at, CancellationToken cancellation)
	{
		await db.TidyMoves.ExecuteDeleteAsync(cancellation);
		await db.TidyFolders.ExecuteDeleteAsync(cancellation);
		await db.Settings.ExecuteUpdateAsync(set => set.SetProperty(s => s.LastTidyAt, at), cancellation);
	}

	private async Task KeepSortedAsync(List<int> imageIds, CancellationToken cancellation)
	{
		if (!library.Status.Tidy.KeepSorted || library.Status.State != Models.LibraryState.Ready)
		{
			return;
		}

		if (await PlacesAsync(cancellation) is not { } places)
		{
			return;
		}

		var moves = places.Moves(imageIds.ToHashSet());
		Unmoved.ForgetImages(imageIds.Except(moves.Select(move => move.ImageId)));
		lock (_requests)
		{
			if (moves.Count > 0 && _keepSortedFailed)
			{
				_keepSortedFailed = false;
				library.ClearTidyError();
			}
		}

		await MoveAsync(moves, places.Imported.GivesInbox, null, null, cancellation);
		library.SetUnmoved(Unmoved.Count);
	}

	private async Task<int> MoveAsync(List<PlannedMove> moves, Func<string, bool> kept, Record? record, Action<int>? progress, CancellationToken cancellation)
	{
		var made = new HashSet<string>(StringComparer.Ordinal);
		var left = new HashSet<string>(StringComparer.Ordinal);
		var filling = moves.SelectMany(move => LibraryFolders.Chain(move.To)).ToHashSet(StringComparer.Ordinal);
		int done = 0;
		int moved = 0;
		foreach (var batch in moves.Chunk(Batch))
		{
			if (library.WhyNotThere() is { } gone)
			{
				library.MarkUnavailable(gone);
				break;
			}

			int batchMoved = await library.OneMoveAtATimeAsync(() => MoveBatchAsync(batch, record, made, left, kept, filling), cancellation);
			if (batchMoved > 0)
			{
				moved += batchMoved;
				library.Moved();
			}

			done += batch.Length;
			progress?.Invoke(done);
			library.SetUnmoved(Unmoved.Count);
		}

		if (moves.Count > 0)
		{
			await library.OneMoveAtATimeAsync(() => RemoveEmptyAsync(made, left, kept, record), cancellation);
		}

		return moved;
	}

	private async Task<int> MoveBatchAsync(
		PlannedMove[] batch,
		Record? record,
		HashSet<string> made,
		HashSet<string> left,
		Func<string, bool> kept,
		HashSet<string> filling)
	{
		bool replaced = false;
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(CancellationToken.None);
		var ids = batch.Select(move => move.FileId).ToList();
		var rows = await db.Files.Where(f => ids.Contains(f.FileId)).ToDictionaryAsync(f => f.FileId, CancellationToken.None);
		var moved = new List<(string From, string To)>();
		var batchMade = new HashSet<string>(StringComparer.Ordinal);
		var batchLeft = new HashSet<string>(StringComparer.Ordinal);
		try
		{
			foreach (var move in batch)
			{
				if (!rows.TryGetValue(move.FileId, out var row) || row.Missing || row.Path != move.From || row.ImageId != move.ImageId)
				{
					Unmoved.Forget(move.FileId);
					continue;
				}

				var moveMade = new HashSet<string>(StringComparer.Ordinal);
				string? to;
				try
				{
					to = await MoveFileAsync(db, move.From, move.To, moveMade);
				}
				catch (Exception e) when (e is IOException or UnauthorizedAccessException)
				{
					RemoveEmpty(TidyPlan.Above(moveMade).Where(moveMade.Contains));
					logger.LogWarning(e, "Couldn't move {Path} into {Folder} in the library at {Root}", move.From, move.To, library.Root);
					Unmoved.Add(new UnmovedFile(move.FileId, move.ImageId, move.From, move.To, TidyProblems.Of(e)));
					continue;
				}
				catch
				{
					RemoveEmpty(TidyPlan.Above(moveMade).Where(moveMade.Contains));
					throw;
				}

				Unmoved.Forget(move.FileId);
				if (to is null)
				{
					RemoveEmpty(TidyPlan.Above(moveMade).Where(moveMade.Contains));
					continue;
				}

				batchMade.UnionWith(moveMade);
				moved.Add((move.From, to));
				row.Path = to;
				if (record is not null)
				{
					if (record.Replacing && !replaced)
					{
						await ForgetLastAsync(db, record.At, CancellationToken.None);
						replaced = true;
					}

					db.TidyMoves.Add(new TidyMove { FileId = move.FileId, From = move.From, To = to });
				}

				await db.SaveChangesAsync(CancellationToken.None);
				batchLeft.Add(LibraryFolders.FolderOf(move.From));
			}

			if (record is not null && moved.Count > 0 && batchMade.Count > 0)
			{
				await RecordMadeAsync(db, batchMade);
			}

			await transaction.CommitAsync(CancellationToken.None);
			if (replaced)
			{
				record!.Replacing = false;
			}
		}
		catch
		{
			PutBack(moved);
			RemoveEmpty(TidyPlan.Above(batchMade).Where(batchMade.Contains));
			throw;
		}

		made.UnionWith(batchMade);
		left.UnionWith(batchLeft);
		var removed = RemoveEmpty(TidyPlan.Above(batchLeft).Where(folder => !filling.Contains(folder) && !kept(folder)));
		if (removed.Count > 0 && record is not null && !record.Replacing)
		{
			await RecordRemovedAsync(db, removed);
		}

		return moved.Count;
	}

	private static async Task RecordMadeAsync(LibraryDb db, HashSet<string> batchMade)
	{
		var existing = await db.TidyFolders
			.Where(f => batchMade.Contains(f.Path))
			.ToDictionaryAsync(f => f.Path, StringComparer.Ordinal, CancellationToken.None);
		foreach (string path in batchMade)
		{
			if (!existing.TryGetValue(path, out var row))
			{
				db.TidyFolders.Add(new TidyFolder { Path = path, Kind = TidyFolderKind.Made });
			}
			else if (row.Kind == TidyFolderKind.Removed)
			{
				db.TidyFolders.Remove(row);
			}
		}

		await db.SaveChangesAsync(CancellationToken.None);
	}

	private static async Task RecordRemovedAsync(LibraryDb db, HashSet<string> removed)
	{
		await using var transaction = await db.Database.BeginTransactionAsync(CancellationToken.None);
		var existing = await db.TidyFolders
			.Where(f => removed.Contains(f.Path))
			.ToDictionaryAsync(f => f.Path, StringComparer.Ordinal, CancellationToken.None);
		foreach (string path in removed)
		{
			if (!existing.TryGetValue(path, out var row))
			{
				db.TidyFolders.Add(new TidyFolder { Path = path, Kind = TidyFolderKind.Removed });
			}
			else if (row.Kind == TidyFolderKind.Made)
			{
				db.TidyFolders.Remove(row);
			}
		}

		await db.SaveChangesAsync(CancellationToken.None);
		await transaction.CommitAsync(CancellationToken.None);
	}

	private async Task<string?> MoveFileAsync(LibraryDb db, string from, string folder, HashSet<string> made)
	{
		FolderChain.Make(library, folder, made);
		string name = LibraryFolders.NameOf(from);
		for (int copy = 0; ; copy++)
		{
			string to = LibraryFolders.PathOf(folder, name, copy);
			if (await db.Files.AnyAsync(f => f.Path == to, CancellationToken.None))
			{
				continue;
			}

			try
			{
				Renames.WithoutReplacing(library.PathOf(from), library.PathOf(to));
				return to;
			}
			catch (FileTakenException)
			{
			}
			catch (FileNotFoundException) when (!File.Exists(library.PathOf(from)))
			{
				return null;
			}
		}
	}

	private void PutBack(List<(string From, string To)> moved)
	{
		foreach (var (from, to) in Enumerable.Reverse(moved))
		{
			try
			{
				Renames.WithoutReplacing(library.PathOf(to), library.PathOf(from));
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException)
			{
				logger.LogError(e, "Couldn't put {To} back at {From} in the library at {Root} after saving its move failed", to, from, library.Root);
			}
		}
	}

	private async Task RemoveEmptyAsync(HashSet<string> made, HashSet<string> left, Func<string, bool> kept, Record? record)
	{
		var removed = RemoveEmpty(TidyPlan.Above(left).Union(made).OrderByDescending(LibraryFolders.DepthOf).Where(folder => !kept(folder)));
		if (removed.Count == 0 || record is null || record.Replacing)
		{
			return;
		}

		await using var db = library.OpenDb();
		await RecordRemovedAsync(db, removed);
	}

	private HashSet<string> RemoveEmpty(IEnumerable<string> folders)
	{
		var removed = new HashSet<string>(StringComparer.Ordinal);
		foreach (string folder in folders)
		{
			var info = new DirectoryInfo(library.PathOf(folder));
			try
			{
				if (info.Exists && info.LinkTarget is null && !info.EnumerateFileSystemInfos().Any())
				{
					info.Delete();
					removed.Add(folder);
				}
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException)
			{
				logger.LogWarning(e, "Couldn't remove the empty folder {Folder} in the library at {Root}", folder, library.Root);
			}
		}

		return removed;
	}

	private async Task UndoAsync(CancellationToken cancellation)
	{
		List<TidyMove> moves;
		List<TidyFolder> folders;
		await using (var db = library.OpenDb())
		{
			moves = await db.TidyMoves.AsNoTracking().OrderByDescending(m => m.TidyMoveId).ToListAsync(cancellation);
			folders = await db.TidyFolders.AsNoTracking().ToListAsync(cancellation);
		}

		await library.SetKeepSortedAsync(false, cancellation);
		lock (_requests)
		{
			_changed.Clear();
		}

		Unmoved.Clear();
		library.SetUnmoved(0);
		library.SetTidying(new TidyProgress(0, moves.Count, true));
		int done = 0;
		int back = 0;
		foreach (var batch in moves.Chunk(Batch))
		{
			if (library.WhyNotThere() is { } gone)
			{
				library.MarkUnavailable(gone);
				return;
			}

			int batchBack = await library.OneMoveAtATimeAsync(() => PutBackBatchAsync(batch), cancellation);
			if (batchBack > 0)
			{
				back += batchBack;
				library.Moved();
			}

			done += batch.Length;
			library.SetTidying(new TidyProgress(done, moves.Count, true));
		}

		await library.OneMoveAtATimeAsync(() => PutFoldersBackAsync(folders), cancellation);
		logger.LogInformation("Undid the last Tidy of the library at {Root}: put back {Back} of {Moved} files", library.Root, back, moves.Count);
		library.Tidied(null);
	}

	private async Task<int> PutBackBatchAsync(TidyMove[] batch)
	{
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(CancellationToken.None);
		var ids = batch.Select(move => move.FileId).ToList();
		var rows = await db.Files.Where(f => ids.Contains(f.FileId)).ToDictionaryAsync(f => f.FileId, CancellationToken.None);
		var moved = new List<(string From, string To)>();
		try
		{
			foreach (var move in batch)
			{
				if (!rows.TryGetValue(move.FileId, out var row) || row.Missing || row.Path != move.To)
				{
					continue;
				}

				if (await db.Files.AnyAsync(f => f.Path == move.From, CancellationToken.None))
				{
					logger.LogInformation("Left {Path} where it is in the library at {Root}: another file is at {From} now", move.To, library.Root, move.From);
					continue;
				}

				try
				{
					FolderChain.Make(library, LibraryFolders.FolderOf(move.From));
					Renames.WithoutReplacing(library.PathOf(move.To), library.PathOf(move.From));
				}
				catch (FileNotFoundException) when (!File.Exists(library.PathOf(move.To)))
				{
					continue;
				}
				catch (Exception e) when (e is IOException or UnauthorizedAccessException)
				{
					logger.LogWarning(e, "Couldn't put {Path} back at {From} in the library at {Root}, so it's left where it is", move.To, move.From, library.Root);
					continue;
				}

				moved.Add((move.To, move.From));
				row.Path = move.From;
				await db.SaveChangesAsync(CancellationToken.None);
			}

			await transaction.CommitAsync(CancellationToken.None);
			return moved.Count;
		}
		catch
		{
			PutBack(moved);
			throw;
		}
	}

	private async Task PutFoldersBackAsync(List<TidyFolder> folders)
	{
		var made = folders.Where(f => f.Kind == TidyFolderKind.Made).Select(f => f.Path).ToHashSet(StringComparer.Ordinal);
		RemoveEmpty(TidyPlan.Above(made).Where(made.Contains));
		foreach (var folder in folders.Where(f => f.Kind == TidyFolderKind.Removed).OrderBy(f => LibraryFolders.DepthOf(f.Path)))
		{
			try
			{
				Directory.CreateDirectory(library.PathOf(folder.Path));
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException)
			{
				logger.LogWarning(e, "Couldn't make the folder {Folder} the last Tidy removed in the library at {Root} again", folder.Path, library.Root);
			}
		}

		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(CancellationToken.None);
		await ForgetLastAsync(db, null, CancellationToken.None);
		await transaction.CommitAsync(CancellationToken.None);
	}
}
