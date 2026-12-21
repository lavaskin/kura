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
	private Task? _loop;

	private enum Job
	{
		Tidy,
		Undo,
	}

	private sealed class Record(DateTime at, bool replacing)
	{
		public DateTime At { get; } = at;

		public bool Started { get; set; } = !replacing;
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

	public static bool InTheWay(DirectoryInfo folder) => folder.LinkTarget is not null || (!folder.Exists && File.Exists(folder.FullName));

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
			library.SetTidying(new TidyProgress(0, 0, job == Job.Undo));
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
			catch (Exception e)
			{
				logger.LogError(e, "Tidying the library at {Root} failed", library.Root);
			}
			finally
			{
				EndJob();
			}
		}
	}

	private void EndJob()
	{
		lock (_requests)
		{
			if (_running is not null)
			{
				_running = null;
				library.SetTidying(null);
			}
		}
	}

	private async Task TidyAsync(CancellationToken cancellation)
	{
		var at = time.GetUtcNow().UtcDateTime;
		TidyInputs inputs;
		await using (var db = library.OpenDb())
		{
			inputs = await TidyInputs.LoadAsync(db, cancellation);
		}

		if (inputs.Places is not { } places)
		{
			return;
		}

		var moves = TidyPlan.Moves(places, inputs.Archived);
		bool retrying = TidyPlan.Retrying(moves, Unmoved);

		var record = await library.OneMoveAtATimeAsync(() => StartAsync(at, retrying, cancellation), cancellation);
		await library.SetKeepSortedAsync(true, cancellation);
		Unmoved.Clear();
		library.SetUnmoved(0);
		library.SetTidying(new TidyProgress(0, moves.Count, false));
		var moved = await MoveAsync(moves, inputs.GivesInbox, record, done => library.SetTidying(new TidyProgress(done, moves.Count, false)), cancellation);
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

		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		await ForgetLastAsync(db, at, cancellation);
		await transaction.CommitAsync(cancellation);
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
		if (!library.Status.KeepSorted || library.Status.State != Models.LibraryState.Ready)
		{
			return;
		}

		TidyInputs inputs;
		await using (var db = library.OpenDb())
		{
			inputs = await TidyInputs.LoadAsync(db, cancellation);
		}

		if (inputs.Places is not { } places)
		{
			return;
		}

		var changed = imageIds.ToHashSet();
		var moves = TidyPlan.Moves(places, inputs.Archived.Where(image => changed.Contains(image.ImageId)));
		Unmoved.ForgetImages(imageIds.Except(moves.Select(move => move.ImageId)));
		await MoveAsync(moves, inputs.GivesInbox, null, null, cancellation);
		library.SetUnmoved(Unmoved.Count);
	}

	private async Task<int> MoveAsync(List<PlannedMove> moves, Func<string, bool> kept, Record? record, Action<int>? progress, CancellationToken cancellation)
	{
		var made = new HashSet<string>(StringComparer.Ordinal);
		var left = new HashSet<string>(StringComparer.Ordinal);
		int done = 0;
		int moved = 0;
		foreach (var batch in moves.Chunk(Batch))
		{
			if (library.WhyNotThere() is { } gone)
			{
				library.MarkUnavailable(gone);
				break;
			}

			int batchMoved = await library.OneMoveAtATimeAsync(() => MoveBatchAsync(batch, record, made, left), cancellation);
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

	private async Task<int> MoveBatchAsync(PlannedMove[] batch, Record? record, HashSet<string> made, HashSet<string> left)
	{
		bool replaced = false;
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(CancellationToken.None);
		var ids = batch.Select(move => move.FileId).ToList();
		var rows = await db.Files.Where(f => ids.Contains(f.FileId)).ToDictionaryAsync(f => f.FileId, CancellationToken.None);
		var moved = new List<(string From, string To)>();
		try
		{
			foreach (var move in batch)
			{
				if (!rows.TryGetValue(move.FileId, out var row) || row.Missing || row.Path != move.From || row.ImageId != move.ImageId)
				{
					Unmoved.Forget(move.FileId);
					continue;
				}

				string? to;
				try
				{
					to = await MoveFileAsync(db, move.From, move.To, made);
				}
				catch (Exception e) when (e is IOException or UnauthorizedAccessException)
				{
					logger.LogWarning(e, "Couldn't move {Path} into {Folder} in the library at {Root}", move.From, move.To, library.Root);
					Unmoved.Add(new UnmovedFile(move.FileId, move.ImageId, move.From, move.To, TidyProblems.Of(e)));
					continue;
				}

				Unmoved.Forget(move.FileId);
				if (to is null)
				{
					continue;
				}

				moved.Add((move.From, to));
				row.Path = to;
				if (record is not null)
				{
					if (!record.Started && !replaced)
					{
						await ForgetLastAsync(db, record.At, CancellationToken.None);
						replaced = true;
					}

					db.TidyMoves.Add(new TidyMove { FileId = move.FileId, From = move.From, To = to });
				}

				await db.SaveChangesAsync(CancellationToken.None);
				left.Add(LibraryFolders.FolderOf(move.From));
			}

			await transaction.CommitAsync(CancellationToken.None);
			if (replaced)
			{
				record!.Started = true;
			}

			return moved.Count;
		}
		catch
		{
			PutBack(moved);
			throw;
		}
	}

	private async Task<string?> MoveFileAsync(LibraryDb db, string from, string folder, HashSet<string>? made)
	{
		MakeFolder(folder, made);
		string name = LibraryFolders.NameOf(from);
		for (int copy = 0; ; copy++)
		{
			string named = copy == 0 ? name : $"{Path.GetFileNameWithoutExtension(name)} ({copy}){Path.GetExtension(name)}";
			string to = folder == LibraryFolders.Root ? named : $"{folder}/{named}";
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

	private void MakeFolder(string folder, HashSet<string>? made)
	{
		foreach (string link in LibraryFolders.Chain(folder).Skip(1))
		{
			var info = new DirectoryInfo(library.PathOf(link));
			if (InTheWay(info))
			{
				throw new InTheWayException(link);
			}

			if (!info.Exists)
			{
				info.Create();
				made?.Add(link);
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

	private async Task<bool> RemoveEmptyAsync(HashSet<string> made, HashSet<string> left, Func<string, bool> kept, Record? record)
	{
		var removed = RemoveEmpty(TidyPlan.Above(left).Union(made).OrderByDescending(LibraryFolders.DepthOf).Where(folder => !kept(folder)));
		if (record is not { Started: true })
		{
			return true;
		}

		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(CancellationToken.None);
		var recorded = await db.TidyFolders.Select(f => f.Path).ToHashSetAsync(StringComparer.Ordinal, CancellationToken.None);
		db.TidyFolders.AddRange(made
			.Except(removed)
			.Where(path => !recorded.Contains(path))
			.Select(path => new TidyFolder { Path = path, Kind = TidyFolderKind.Made }));
		db.TidyFolders.AddRange(removed
			.Except(made)
			.Where(path => !recorded.Contains(path))
			.Select(path => new TidyFolder { Path = path, Kind = TidyFolderKind.Removed }));
		await db.SaveChangesAsync(CancellationToken.None);
		await transaction.CommitAsync(CancellationToken.None);
		return true;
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
			library.SetUnmoved(Unmoved.Count);
		}

		await library.OneMoveAtATimeAsync(() => ForgetAsync(folders), cancellation);
		logger.LogInformation(
			"Undid the last Tidy of the library at {Root}: put back {Back} of {Moved} files, and couldn't put back {Unmoved}",
			library.Root,
			back,
			moves.Count,
			Unmoved.Count);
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

				try
				{
					if (await db.Files.AnyAsync(f => f.Path == move.From, CancellationToken.None))
					{
						throw new FileTakenException(move.From);
					}

					MakeFolder(LibraryFolders.FolderOf(move.From), null);
					Renames.WithoutReplacing(library.PathOf(move.To), library.PathOf(move.From));
				}
				catch (FileNotFoundException) when (!File.Exists(library.PathOf(move.To)))
				{
					continue;
				}
				catch (Exception e) when (e is IOException or UnauthorizedAccessException)
				{
					logger.LogWarning(e, "Couldn't put {Path} back at {From} in the library at {Root}", move.To, move.From, library.Root);
					Unmoved.Add(new UnmovedFile(move.FileId, row.ImageId ?? 0, move.To, LibraryFolders.FolderOf(move.From), TidyProblems.Of(e)));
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

	private async Task<bool> ForgetAsync(List<TidyFolder> folders)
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
		return true;
	}
}
