using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Kura.Folders;
using Kura.Http;
using Kura.Indexing;
using Kura.Models;

namespace Kura.Libraries;

public sealed class ImportLease(Library library) : IDisposable
{
	private int _ended;

	public Library Library { get; } = library;

	public void Dispose()
	{
		if (Interlocked.Exchange(ref _ended, 1) == 0)
		{
			Library.EndImport();
		}
	}
}

public sealed class LibraryService(
	LibraryList list,
	IServiceProvider services,
	PauseGate pause,
	LibraryChanges changes,
	TimeProvider time,
	ILogger<LibraryService> logger) : IHostedService
{
	private const string KeepSortedRefusal = "Couldn't keep the library sorted";

	private static readonly TimeSpan ChangesAtMostEvery = TimeSpan.FromMilliseconds(250);

	private readonly SemaphoreSlim _editing = new(1, 1);
	private readonly Lock _restoresLock = new();
	private readonly Dictionary<string, Task> _restores = [];
	private readonly Lock _stopLock = new();
	private ImmutableArray<Library> _open = [];
	private Task? _stopped;

	public Task StartAsync(CancellationToken cancellationToken)
	{
		pause.Changed += changes.Notify;
		_open = [.. list.Load().Select(Create)];
		foreach (var library in _open)
		{
			_ = library.OpenAsync();
		}

		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken cancellationToken)
	{
		lock (_stopLock)
		{
			return _stopped ??= CloseAllAsync();
		}
	}

	private async Task CloseAllAsync()
	{
		pause.Changed -= changes.Notify;
		Task[] restoring;
		lock (_restoresLock)
		{
			restoring = [.. _restores.Values];
		}

		await Task.WhenAll(restoring);
		var open = _open;
		_open = [];
		foreach (var library in open)
		{
			await library.DisposeAsync();
		}
	}

	public IReadOnlyList<LibraryResponse> List() => [.. _open.Select(Respond)];

	public LibraryResponse Get(string id) => Respond(Find(id));

	public Library Find(string id) =>
		_open.FirstOrDefault(library => library.Entry.Id == id) ?? throw RefusedException.NotFound("Couldn't find that library.");

	public async Task<Library> FindOpenAsync(string id, CancellationToken cancellation, string? refusalWhileRestoring = null)
	{
		if (RestoreOf(id) is { } restore)
		{
			if (refusalWhileRestoring is not null)
			{
				throw Restoring(refusalWhileRestoring);
			}

			await restore.WaitAsync(cancellation);
		}

		var library = Find(id);
		if (library.Status.State != LibraryState.Ready && (await library.OpenAsync().WaitAsync(cancellation)).Error is { } error)
		{
			throw RefusedException.Conflict(error);
		}

		return library;
	}

	public SnapshotListResponse Snapshots(string id) => Find(id).Snapshots.List();

	public async Task RetryIndexingAsync(string id, CancellationToken cancellation) =>
		(await FindOpenAsync(id, cancellation)).RetryIndexing();

	public async Task<ImportLease> BeginImportAsync(string id, CancellationToken cancellation, string refusal)
	{
		await FindOpenAsync(id, cancellation, refusal);
		await _editing.WaitAsync(cancellation);
		try
		{
			if (RestoreOf(id) is not null)
			{
				throw Restoring(refusal);
			}

			var library = Find(id);
			if (library.Status.State != LibraryState.Ready)
			{
				throw RefusedException.Conflict(library.Status.Error ?? $"{refusal}: the library isn't ready.");
			}

			if (!await library.TryBeginImportAsync(cancellation))
			{
				throw TidyService.Tidying(refusal);
			}

			return new ImportLease(library);
		}
		finally
		{
			_editing.Release();
		}
	}

	public async Task<TidyStart> StartTidyAsync(Library library, bool undo, string refusal, CancellationToken cancellation)
	{
		await _editing.WaitAsync(cancellation);
		try
		{
			if (RestoreOf(library.Entry.Id) is not null)
			{
				throw Restoring(refusal);
			}

			if (!ReferenceEquals(_open.FirstOrDefault(open => open.Entry.Id == library.Entry.Id), library))
			{
				throw RefusedException.Conflict($"{refusal}: the library changed meanwhile. Try again.");
			}

			return await library.StartTidyAsync(undo, cancellation);
		}
		finally
		{
			_editing.Release();
		}
	}

	public async Task<LibraryResponse> ChangeAsync(string id, ChangeLibraryRequest request, CancellationToken cancellation)
	{
		var library = await FindOpenAsync(id, cancellation, request.KeepSorted == true ? KeepSortedRefusal : null);
		if (request.SimilarAlike is { } alike && alike is < PerceptualHashes.LeastAlike or > 100)
		{
			throw RefusedException.BadRequest($"Couldn't change how alike similar images are: give a percentage from {PerceptualHashes.LeastAlike} to 100.");
		}

		if (request.LookUpFrom is { } from && !Enum.IsDefined(from))
		{
			throw RefusedException.BadRequest("Couldn't change which images to look up: choose inbox or all.");
		}

		if (request.KeepSorted == true)
		{
			await library.CoordinateAsync(async () =>
			{
				if (RestoreOf(id) is not null)
				{
					throw Restoring(KeepSortedRefusal);
				}

				if (!ReferenceEquals(_open.FirstOrDefault(open => open.Entry.Id == id), library))
				{
					throw RefusedException.Conflict($"{KeepSortedRefusal}: the library changed meanwhile. Try again.");
				}

				if (library.Status.Tidy.TidiedAt is null)
				{
					throw RefusedException.Conflict($"{KeepSortedRefusal}: tidy it first, to see what kura would move.");
				}

				if (library.Tidying)
				{
					throw RefusedException.Conflict($"{KeepSortedRefusal}: kura is tidying it, or putting its files back. Try again once that's done.");
				}

				if (library.Importing)
				{
					throw RefusedException.Conflict($"{KeepSortedRefusal}: kura is importing its folders. Try again once that's done.");
				}

				await library.SetKeepSortedAsync(true, cancellation);
			}, cancellation);
		}

		if (request.Ratings is { } ratings)
		{
			await library.SetRatingsAsync(ratings, cancellation);
		}

		if (request.KeepSorted == false)
		{
			await library.SetKeepSortedAsync(false, cancellation);
		}

		if (request.SimilarAlike is { } validAlike)
		{
			await library.SetSimilarAlikeAsync(validAlike, cancellation);
		}

		if (request.LookUpFrom is not null || request.LookUpAutomatically is not null)
		{
			await library.SetLookUpAsync(request.LookUpFrom, request.LookUpAutomatically, cancellation);
		}

		if (request.SuggestExistingOnly is { } existingOnly)
		{
			await library.SetSuggestExistingOnlyAsync(existingOnly, cancellation);
		}

		return Respond(library);
	}

	public async Task<LibraryResponse> AddAsync(string? path, CancellationToken cancellation)
	{
		string folder = FolderFrom(path);
		await _editing.WaitAsync(cancellation);
		try
		{
			RefuseUnlessAddable(folder);
			string kuraFolder = Path.Combine(folder, Library.KuraFolderName);
			bool makesKuraFolder = !Directory.Exists(kuraFolder);
			string name = Path.GetFileName(folder) is { Length: > 0 } last ? last : folder;
			var library = Create(new LibraryEntry(Slug.Unique(name, _open.Select(l => l.Entry.Id)), name, folder));
			try
			{
				if (!CanWrite(kuraFolder))
				{
					throw Refused($"kura can't write to {folder}, and it needs to make a {Library.KuraFolderName} folder there.");
				}

				if ((await library.OpenAsync(create: true)).Reason is { } reason)
				{
					throw Refused(reason);
				}

				var next = _open.Add(library);
				list.Save([.. next.Select(l => l.Entry)]);
				_open = next;
			}
			catch
			{
				await library.DisposeAsync();
				if (makesKuraFolder)
				{
					RemoveKuraFolder(kuraFolder);
				}

				throw;
			}

			changes.Notify();
			return Respond(library);
		}
		finally
		{
			_editing.Release();
		}
	}

	public async Task RemoveAsync(string id, CancellationToken cancellation)
	{
		await _editing.WaitAsync(cancellation);
		try
		{
			var library = Find(id);
			if (RestoreOf(id) is not null)
			{
				throw RefusedException.Conflict("Couldn't remove the library: kura is restoring a snapshot of it. Try again once that's done.");
			}

			var next = _open.Remove(library);
			list.Save([.. next.Select(l => l.Entry)]);
			_open = next;
			changes.Notify();
			await library.DisposeAsync();
		}
		finally
		{
			_editing.Release();
		}
	}

	public async Task<RestoredSnapshotResponse> RestoreAsync(string id, RestoreSnapshotRequest request, CancellationToken cancellation)
	{
		const string Refusal = Libraries.Snapshots.RestoreRefusal;
		var restored = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		Library old;
		await _editing.WaitAsync(cancellation);
		try
		{
			old = Find(id);
			if (!Directory.Exists(old.Root))
			{
				throw RefusedException.Conflict($"{Refusal}: there's no folder at {old.Root} any more.");
			}

			await old.CoordinateAsync(() =>
			{
				if (old.Tidying)
				{
					throw TidyService.Tidying(Refusal);
				}

				if (old.Importing)
				{
					throw RefusedException.Conflict($"{Refusal}: kura is importing the library's folders. Try again once that's done.");
				}

				lock (_restoresLock)
				{
					if (!_restores.TryAdd(id, restored.Task))
					{
						throw RefusedException.Conflict($"{Refusal}: kura is restoring one already. Try again once that's done.");
					}
				}

				return Task.CompletedTask;
			}, cancellation);
		}
		finally
		{
			_editing.Release();
		}

		try
		{
			string prepared = await old.Snapshots.PrepareRestoreAsync(request.FileName, cancellation);
			var swapped = await SwapAsync(old, prepared);
			return new RestoredSnapshotResponse(Respond(Find(id)), swapped.Replaced, swapped.MovedAside);
		}
		finally
		{
			lock (_restoresLock)
			{
				_restores.Remove(id);
			}

			restored.SetResult();
		}
	}

	public async IAsyncEnumerable<IReadOnlyList<LibraryResponse>> WatchAsync([EnumeratorCancellation] CancellationToken cancellation)
	{
		while (true)
		{
			var next = changes.Next;
			yield return List();
			if (!await NextChangeAsync(next, cancellation))
			{
				yield break;
			}
		}
	}

	private async Task<bool> NextChangeAsync(Task next, CancellationToken cancellation)
	{
		try
		{
			await next.WaitAsync(cancellation);
			await Task.Delay(ChangesAtMostEvery, time, cancellation);
			return true;
		}
		catch (OperationCanceledException)
		{
			return false;
		}
	}

	private Library Create(LibraryEntry entry) => ActivatorUtilities.CreateInstance<Library>(services, entry);

	private Task? RestoreOf(string id)
	{
		lock (_restoresLock)
		{
			return _restores.GetValueOrDefault(id);
		}
	}

	private async Task<SwappedDatabase> SwapAsync(Library old, string prepared)
	{
		await old.CloseForRestoreAsync();
		var fresh = Create(old.Entry);
		try
		{
			var swapped = await fresh.Snapshots.SwapInAsync(prepared);
			fresh.Restored(time.GetUtcNow().UtcDateTime);
			logger.LogInformation("Restored a snapshot of the library at {Root}, snapshotting the database it replaced as {Replaced}", old.Root, swapped.Replaced ?? swapped.MovedAside);
			return swapped;
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			logger.LogError(e, "Couldn't put a snapshot in place of the database of the library at {Root}", old.Root);
			fresh.Snapshots.Discard(prepared);
			throw RefusedException.Conflict($"{Libraries.Snapshots.RestoreRefusal}: kura couldn't put it in place of the library's database in {fresh.KuraFolder}.");
		}
		finally
		{
			await _editing.WaitAsync(CancellationToken.None);
			try
			{
				_open = _open.Replace(old, fresh);
			}
			finally
			{
				_editing.Release();
			}

			changes.Notify();
			await fresh.OpenAsync();
		}
	}

	private LibraryResponse Respond(Library library)
	{
		var status = library.Status;
		return new LibraryResponse(
			library.Entry.Id,
			library.Entry.Name,
			library.Entry.Path,
			status.State,
			status.Error,
			status.Counts.Images,
			status.Counts.Unreadable,
			status.Counts.Ignored,
			status.Counts.Duplicates,
			status.Counts.Similar,
			status.SimilarAlike,
			status.Indexing.Progress is { } progress ? new IndexingResponse(progress.Done, progress.Found, pause.Paused) : null,
			status.Indexing.IndexedAt,
			status.Counts.NewestImageId,
			status.Ratings,
			status.Import.Progress is { } importing ? new ImportingResponse(importing.Done, importing.Images) : null,
			status.Import.ImportedAt,
			status.Tidy.KeepSorted,
			status.Tidy.TidiedAt,
			status.Tidy.Progress is { } tidying ? new TidyingResponse(tidying.Done, tidying.Files, tidying.Undoing) : null,
			status.Tidy.UnmovedCount,
			status.Tidy.Levels,
			status.Tidy.NestedLevels,
			status.Tidy.FallbackCategoryId,
			status.Tidy.MovedAt,
			status.RestoredAt,
			status.Import.Error,
			status.Indexing.Error,
			status.Tidy.Error,
			status.LookUp.From,
			status.LookUp.Automatically,
			status.LookUp.SuggestExistingOnly,
			status.LookUp.Progress is { } lookingUp ? new LookUpProgressResponse(lookingUp.Done, lookingUp.Images) : null,
			status.LookUp.Last is { } last ? new LastLookUpResponse(last.Images, last.Found) : null,
			status.LookUp.Error);
	}

	private static string FolderFrom(string? path)
	{
		string folder = path?.Trim() ?? "";
		if (folder.Length == 0)
		{
			throw Refused("choose a folder.");
		}

		return FolderPaths.FromTyped(folder) ?? throw Refused("give the folder's full path, starting with / or ~.");
	}

	private void RefuseUnlessAddable(string folder)
	{
		if (File.Exists(folder))
		{
			throw Refused($"{folder} is a file, not a folder.");
		}

		if (!Directory.Exists(folder))
		{
			throw Refused($"there's no folder at {folder}.");
		}

		string real = FolderPaths.Real(folder);
		foreach (var other in _open)
		{
			string otherReal = FolderPaths.Real(other.Root);
			if (otherReal == real)
			{
				throw Refused($"{folder} is already the library {other.Entry.Name}.", StatusCodes.Status409Conflict);
			}

			if (FolderPaths.Contains(otherReal, real))
			{
				throw Refused($"{folder} is inside the library {other.Entry.Name}.", StatusCodes.Status409Conflict);
			}

			if (FolderPaths.Contains(real, otherReal))
			{
				throw Refused($"{folder} holds the library {other.Entry.Name}.", StatusCodes.Status409Conflict);
			}
		}
	}

	private static bool CanWrite(string kuraFolder)
	{
		try
		{
			Directory.CreateDirectory(kuraFolder);
			string probe = Path.Combine(kuraFolder, $".write-test-{Guid.NewGuid():N}");
			File.WriteAllBytes(probe, []);
			File.Delete(probe);
			return true;
		}
		catch (Exception e) when (e is UnauthorizedAccessException or IOException)
		{
			return false;
		}
	}

	private void RemoveKuraFolder(string kuraFolder)
	{
		try
		{
			if (Directory.Exists(kuraFolder))
			{
				Directory.Delete(kuraFolder, recursive: true);
			}
		}
		catch (Exception e) when (e is UnauthorizedAccessException or IOException)
		{
			logger.LogWarning(e, "Couldn't remove the {KuraFolder} folder kura made for a library it then couldn't add", kuraFolder);
		}
	}

	private static RefusedException Restoring(string refusal) =>
		RefusedException.Conflict($"{refusal}: kura is restoring a snapshot of the library. Try again once that's done.");

	private static RefusedException Refused(string reason, int status = StatusCodes.Status400BadRequest) =>
		new(status, $"Couldn't add the library: {reason}");
}
