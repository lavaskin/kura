using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Kura.Http;
using Kura.Indexing;
using Kura.Models;

namespace Kura.Libraries;

public sealed class LibraryService(
	LibraryList list,
	IServiceProvider services,
	PauseGate pause,
	LibraryChanges changes,
	TimeProvider time,
	ILogger<LibraryService> logger) : IHostedService
{
	private static readonly TimeSpan ChangesAtMostEvery = TimeSpan.FromMilliseconds(250);

	private readonly SemaphoreSlim _editing = new(1, 1);
	private ImmutableArray<Library> _open = [];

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

	public async Task StopAsync(CancellationToken cancellationToken)
	{
		pause.Changed -= changes.Notify;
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

	public async Task<Library> FindOpenAsync(string id, CancellationToken cancellation)
	{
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

	public async Task<LibraryResponse> ChangeAsync(string id, ChangeLibraryRequest request, CancellationToken cancellation)
	{
		var library = await FindOpenAsync(id, cancellation);
		if (request.Ratings is { } ratings)
		{
			await library.SetRatingsAsync(ratings, cancellation);
		}

		if (request.KeepSorted is { } keepSorted)
		{
			if (keepSorted && library.Status.TidiedAt is null)
			{
				throw RefusedException.Conflict("Couldn't keep the library sorted: tidy it first, to see what kura would move.");
			}

			if (keepSorted && library.Tidying)
			{
				throw RefusedException.Conflict("Couldn't keep the library sorted: kura is tidying it, or putting its files back. Try again once that's done.");
			}

			await library.SetKeepSortedAsync(keepSorted, cancellation);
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

	private LibraryResponse Respond(Library library)
	{
		var status = library.Status;
		return new LibraryResponse(
			library.Entry.Id,
			library.Entry.Name,
			library.Entry.Path,
			status.State,
			status.Error,
			status.ImageCount,
			status.UnreadableCount,
			status.IgnoredCount,
			status.DuplicateCount,
			status.Indexing is { } progress ? new IndexingResponse(progress.Done, progress.Found, pause.Paused) : null,
			status.IndexedAt,
			status.NewestImageId,
			status.Ratings,
			status.Importing is { } importing ? new ImportingResponse(importing.Done, importing.Images) : null,
			status.ImportedAt,
			status.KeepSorted,
			status.TidiedAt,
			status.Tidying is { } tidying ? new TidyingResponse(tidying.Done, tidying.Files, tidying.Undoing) : null,
			status.UnmovedCount,
			status.Levels,
			status.NestedLevels,
			status.FallbackCategoryId,
			status.MovedAt,
			status.ImportError,
			status.IndexingError,
			status.TidyError);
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

	private static RefusedException Refused(string reason, int status = StatusCodes.Status400BadRequest) =>
		new(status, $"Couldn't add the library: {reason}");
}
