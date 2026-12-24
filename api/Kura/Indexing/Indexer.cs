using System.Collections.Concurrent;
using Kura.Adding;
using Kura.Data;
using Kura.Folders;
using Kura.Libraries;
using Kura.Models;
using Microsoft.EntityFrameworkCore;

namespace Kura.Indexing;

public sealed class Indexer(Library library, BackgroundWork work, MediaReader reader, TimeProvider time, ILogger<Indexer> logger) : IAsyncDisposable
{
	private static readonly TimeSpan Settle = TimeSpan.FromSeconds(1);
	private static readonly TimeSpan RefreshEvery = TimeSpan.FromMilliseconds(500);

	private readonly CancellationTokenSource _stop = new();
	private readonly SemaphoreSlim _wake = new(0);
	private readonly Lock _requests = new();
	private readonly HashSet<string> _paths = new(StringComparer.Ordinal);
	private readonly HashSet<string> _readAgain = new(StringComparer.Ordinal);
	private readonly HashSet<string> _failedPaths = new(StringComparer.Ordinal);
	private readonly HashSet<string> _failedReadAgain = new(StringComparer.Ordinal);
	private bool _fullPass;
	private bool _failedFull;
	private int _expected;
	private TaskCompletionSource _idle = Finished();
	private Task? _loop;

	public Task Idle
	{
		get
		{
			lock (_requests)
			{
				return _idle.Task;
			}
		}
	}

	public void Start()
	{
		lock (_requests)
		{
			_loop ??= Task.Run(() => LoopAsync(_stop.Token));
		}
	}

	public void RequestFullPass()
	{
		lock (_requests)
		{
			_fullPass = true;
			Wake();
		}
	}

	public void ExpectPaths()
	{
		lock (_requests)
		{
			_expected++;
			Busy();
		}
	}

	public void RequestExpectedPaths(IEnumerable<string> paths)
	{
		lock (_requests)
		{
			_expected--;
			_paths.UnionWith(paths);
			Wake();
		}
	}

	public void RequestReadAgain(IReadOnlyCollection<string> paths)
	{
		lock (_requests)
		{
			_paths.UnionWith(paths);
			_readAgain.UnionWith(paths);
			Wake();
		}
	}

	public void RetryFailed()
	{
		lock (_requests)
		{
			if (_failedFull || _failedPaths.Count > 0)
			{
				Wake();
			}
		}
	}

	public async ValueTask DisposeAsync()
	{
		await _stop.CancelAsync();
		if (_loop is not null)
		{
			await _loop;
		}

		_stop.Dispose();
	}

	private static TaskCompletionSource Finished()
	{
		var finished = new TaskCompletionSource();
		finished.SetResult();
		return finished;
	}

	private void Busy()
	{
		if (_idle.Task.IsCompleted)
		{
			_idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		}
	}

	private void Wake()
	{
		Busy();
		if (_wake.CurrentCount == 0)
		{
			_wake.Release();
		}
	}

	private async Task LoopAsync(CancellationToken cancellation)
	{
		while (!cancellation.IsCancellationRequested)
		{
			bool full = false;
			string[] paths = [];
			HashSet<string> readAgain = [];
			try
			{
				await _wake.WaitAsync(cancellation);
				lock (_requests)
				{
					full = _fullPass || _failedFull;
					paths = [.. _paths.Union(_failedPaths)];
					readAgain = new HashSet<string>(_readAgain.Union(_failedReadAgain), StringComparer.Ordinal);
					_fullPass = false;
					_failedFull = false;
					_paths.Clear();
					_failedPaths.Clear();
					_readAgain.Clear();
					_failedReadAgain.Clear();
				}

				if (full || paths.Length > 0)
				{
					library.ClearIndexingError();
					await PassAsync(full, paths, readAgain, cancellation);
				}
			}
			catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
			{
				return;
			}
			catch (Exception e) when (!cancellation.IsCancellationRequested)
			{
				logger.LogError(e, "Indexing the library at {Root} failed", library.Root);
				Failed(e, full, paths, readAgain);
			}
			catch (Exception e)
			{
				logger.LogWarning(e, "Indexing the library at {Root} failed while it was stopping", library.Root);
				return;
			}

			lock (_requests)
			{
				if (!_fullPass && _paths.Count == 0 && _expected == 0)
				{
					_idle.TrySetResult();
				}
			}
		}
	}

	private void Failed(Exception failure, bool full, string[] paths, HashSet<string> readAgain)
	{
		lock (_requests)
		{
			_failedFull |= full;
			_failedPaths.UnionWith(paths);
			_failedReadAgain.UnionWith(readAgain);
		}

		library.EndIndexing(library.CheckStillThere() ? BackgroundFailures.Indexing(failure) : null);
	}

	private async Task PassAsync(bool full, IReadOnlyCollection<string> paths, IReadOnlySet<string> readAgain, CancellationToken cancellation)
	{
		if (library.Status.State != LibraryState.Ready)
		{
			return;
		}

		string root = library.Root;
		if (library.WhyNotThere() is { } notThere)
		{
			library.MarkUnavailable(notThere);
			return;
		}

		await using var db = library.OpenDb();
		await db.Database.OpenConnectionAsync(cancellation);
		await db.Database.ExecuteSqlRawAsync("PRAGMA synchronous=NORMAL;", cancellation);

		var (gone, toRead, settling) = await library.OneMoveAtATimeAsync(
			() => FindChangesAsync(db, root, full, paths, readAgain, cancellation),
			cancellation);
		if (settling.Count > 0)
		{
			ExpectPaths();
			_ = RequestLaterAsync(settling, cancellation);
		}

		if (toRead.Count > 0)
		{
			await ReadAllAsync(db, root, [.. toRead.OrderBy(file => file.Modified)], cancellation);
		}

		bool similar = library.Status.State == LibraryState.Ready && await SimilarImages.FindAsync(db, library, work, reader, cancellation);
		if ((gone || toRead.Count > 0) && library.Status.State == LibraryState.Ready)
		{
			await library.RefreshAfterPassAsync(db, cancellation);
		}
		else if (similar && library.Status.State == LibraryState.Ready)
		{
			await library.RefreshAsync(db, cancellation);
		}

		library.LookUpIfAutomatic();
	}

	private async Task<(bool Gone, List<DiskFile> ToRead, List<string> Settling)> FindChangesAsync(
		LibraryDb db,
		string root,
		bool full,
		IReadOnlyCollection<string> paths,
		IReadOnlySet<string> readAgain,
		CancellationToken cancellation)
	{
		var known = await db.Files.AsNoTracking()
			.Select(f => new KnownFile(f.FileId, f.Path, f.Size, f.DateModified, f.Missing, f.Problem, f.Image == null ? null : f.Image.Sha256))
			.ToDictionaryAsync(f => f.Path, StringComparer.Ordinal, cancellation);
		var onDisk = full ? FolderScan.All(root) : FolderScan.Paths(root, paths);

		var gone = known.Values
			.Where(k => !k.Missing && !onDisk.ContainsKey(k.Path) && (full || FolderScan.InScope(k.Path, paths)))
			.Select(k => k.FileId)
			.ToList();
		if (gone.Count > 0)
		{
			await MarkGoneAsync(db, gone, cancellation);
		}

		var now = time.GetUtcNow().UtcDateTime;
		var toRead = new List<DiskFile>();
		var settling = new List<string>();
		foreach (var file in onDisk.Values.Where(file => NeedsReading(file, known.GetValueOrDefault(file.Path), full, readAgain)))
		{
			var age = now - file.Modified;
			if (age >= TimeSpan.Zero && age < Settle)
			{
				settling.Add(file.Path);
			}
			else
			{
				toRead.Add(file);
			}
		}

		return (gone.Count > 0, toRead, settling);
	}

	private bool NeedsReading(DiskFile file, KnownFile? known, bool full, IReadOnlySet<string> readAgain) =>
		known is null
		|| known.Missing
		|| known.Size != file.Size
		|| known.DateModified != file.Modified
		|| ((full || readAgain.Contains(file.Path)) && known.Problem is { } problem && !problem.IsInFile())
		|| (full && known.Sha256 is not null && !library.Thumbnails.Exists(known.Sha256));

	private static async Task MarkGoneAsync(LibraryDb db, List<int> gone, CancellationToken cancellation)
	{
		await db.Files
			.Where(f => gone.Contains(f.FileId) && f.ImageId == null)
			.ExecuteDeleteAsync(cancellation);
		await db.Files
			.Where(f => gone.Contains(f.FileId) && f.ImageId != null)
			.ExecuteUpdateAsync(set => set.SetProperty(f => f.Missing, true), cancellation);
	}

	private async Task ReadAllAsync(LibraryDb db, string root, List<DiskFile> files, CancellationToken cancellation)
	{
		var knownHashes = new ConcurrentDictionary<string, bool>(
			await db.Images.Select(i => i.Sha256).ToDictionaryAsync(sha256 => sha256, _ => true, cancellation));
		library.SetProgress(new IndexingProgress(0, files.Count));
		using var pass = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
		List<Task<FileReading>> reads = [.. files.Select(file => work.Run(() => reader.Read(root, file, library.Thumbnails, knownHashes.ContainsKey), pass.Token))];
		try
		{
			int done = 0;
			long refreshedAt = time.GetTimestamp();
			await foreach (var read in Task.WhenEach(reads).WithCancellation(cancellation))
			{
				var reading = await read;
				if (reading.Problem is { } problem && !problem.IsInFile() && library.WhyNotThere() is { } gone)
				{
					library.MarkUnavailable(gone);
					return;
				}

				if (!await ApplyUnderMoveLockAsync(db, reading, knownHashes, cancellation))
				{
					reading = await work.Run(() => reader.Read(root, reading.File, library.Thumbnails, _ => false), pass.Token);
					if (reading.Problem is { } rereadProblem && !rereadProblem.IsInFile() && library.WhyNotThere() is { } goneAgain)
					{
						library.MarkUnavailable(goneAgain);
						return;
					}

					if (!await ApplyUnderMoveLockAsync(db, reading, knownHashes, cancellation))
					{
						RequeuePath(reading.File.Path);
					}
				}

				library.SetProgress(new IndexingProgress(++done, files.Count));
				if (time.GetElapsedTime(refreshedAt) >= RefreshEvery)
				{
					await library.RefreshAsync(db, cancellation);
					refreshedAt = time.GetTimestamp();
				}
			}
		}
		finally
		{
			await pass.CancelAsync();
			await Task.WhenAll(reads.Cast<Task>()).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			library.SetProgress(null);
			Malloc.Trim();
		}
	}

	private Task<bool> ApplyUnderMoveLockAsync(
		LibraryDb db,
		FileReading reading,
		ConcurrentDictionary<string, bool> knownHashes,
		CancellationToken cancellation) =>
		library.OneMoveAtATimeAsync(() => ApplyAsync(db, reading, knownHashes, cancellation), cancellation);

	private async Task<bool> ApplyAsync(LibraryDb db, FileReading reading, ConcurrentDictionary<string, bool> knownHashes, CancellationToken cancellation)
	{
		db.ChangeTracker.Clear();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		if (!File.Exists(library.PathOf(reading.File.Path)))
		{
			return true;
		}

		var file = await db.Files.SingleOrDefaultAsync(f => f.Path == reading.File.Path, cancellation);
		Image? landed = null;
		bool unchanged = file is not null && file.Size == reading.File.Size && file.DateModified == reading.File.Modified;
		if (reading.Hashes is not { } hashes)
		{
			file ??= db.Files.Add(new LibraryFile { Path = reading.File.Path }).Entity;
			file.ImageId = null;
			file.Problem = reading.Problem;
		}
		else
		{
			var image = await db.Images.SingleOrDefaultAsync(i => i.Sha256 == hashes.Sha256, cancellation);
			if (image is null)
			{
				if (reading.Media is not { } media || !library.Thumbnails.Exists(hashes.Sha256))
				{
					knownHashes.TryRemove(hashes.Sha256, out _);
					return false;
				}

				image = db.Images.Add(new Image
				{
					Sha256 = hashes.Sha256,
					Md5 = hashes.Md5,
					Size = reading.File.Size,
					DeletedBefore = await db.DeletedImages.AnyAsync(d => d.Sha256 == hashes.Sha256, cancellation),
					Width = media.Width,
					Height = media.Height,
					MediaType = media.MediaType,
					DurationSeconds = media.DurationSeconds,
					DateAdded = time.GetUtcNow().UtcDateTime,
					PerceptualHash = media.PerceptualHash,
				}).Entity;
				landed = image;
			}
			else
			{
				if (image.PerceptualHash is null && reading.Media?.PerceptualHash is { } hash)
				{
					image.PerceptualHash = hash;
				}

				if (file is null)
				{
					file = await db.Files.FirstOrDefaultAsync(f => f.ImageId == image.ImageId && f.Missing, cancellation);
				}
			}

			file ??= db.Files.Add(new LibraryFile { Path = reading.File.Path }).Entity;
			file.Path = reading.File.Path;
			file.Image = image;
			file.Problem = null;
		}

		file.Ignored = file.Ignored && unchanged && reading.Problem is not null;
		file.Size = reading.File.Size;
		file.DateModified = reading.File.Modified;
		file.Missing = false;
		await db.SaveChangesAsync(cancellation);
		bool added = reading.Hashes is { } read && await AddedFiles.GiveAsync(db, time, file.Image!, read.Sha256, cancellation);
		if (!added && landed is not null)
		{
			await Neighbours.GiveAsync(db, time, landed, file.Path, cancellation);
		}

		if (reading.Problem is { } problem && problem.IsInFile())
		{
			await AddedFiles.ForgetAsync(db, file.Path, cancellation);
		}

		await transaction.CommitAsync(cancellation);
		if (reading.Hashes is { } saved)
		{
			knownHashes.TryAdd(saved.Sha256, true);
		}

		if (added)
		{
			library.ImagesChanged([file.Image!.ImageId]);
		}

		return true;
	}

	private void RequeuePath(string path)
	{
		lock (_requests)
		{
			_paths.Add(path);
			Wake();
		}
	}

	private async Task RequestLaterAsync(IReadOnlyCollection<string> paths, CancellationToken cancellation)
	{
		try
		{
			await Task.Delay(Settle, time, cancellation);
			RequestExpectedPaths(paths);
		}
		catch (OperationCanceledException)
		{
		}
	}

	private sealed record KnownFile(int FileId, string Path, long Size, DateTime DateModified, bool Missing, FileProblem? Problem, string? Sha256);
}
