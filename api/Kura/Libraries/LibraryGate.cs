using Kura.Http;
using Kura.Models;

namespace Kura.Libraries;

public sealed class LibraryGate
{
	private readonly SemaphoreSlim _turn = new(1, 1);
	private readonly Lock _state = new();
	private Library? _library;
	private TaskCompletionSource? _restored;
	private int _importsStarting;

	public Task? Restoring
	{
		get
		{
			lock (_state)
			{
				return _restored?.Task;
			}
		}
	}

	public bool ImportStarting
	{
		get
		{
			lock (_state)
			{
				return _importsStarting > 0;
			}
		}
	}

	public void OpenTo(Library library)
	{
		lock (_state)
		{
			_library = library;
		}
	}

	public void CloseForRemoval()
	{
		lock (_state)
		{
			if (_restored is not null)
			{
				throw RestoreUnderWay("Couldn't remove the library", "it");
			}

			_library = null;
		}
	}

	public async Task CloseOnceRestoredAsync()
	{
		while (true)
		{
			Task restored;
			lock (_state)
			{
				if (_restored is null)
				{
					_library = null;
					return;
				}

				restored = _restored.Task;
			}

			await restored;
		}
	}

	public async Task<Lease> BeginImportAsync(string refusal, CancellationToken cancellation)
	{
		using var turn = await TakeTurnAsync(cancellation);
		lock (_state)
		{
			var library = Current(refusal);
			if (library.Status.State != LibraryState.Ready)
			{
				throw RefusedException.Conflict(library.Status.Error ?? $"{refusal}: the library isn't ready.");
			}

			RefuseWhileTidying(library, refusal);
			_importsStarting++;
			return new Lease(library, EndImportStarting);
		}
	}

	public async Task StartTidyAsync(Library library, bool undo, string refusal, CancellationToken cancellation)
	{
		using var turn = await TakeTurnAsync(cancellation);
		lock (_state)
		{
			RefuseUnlessCurrent(library, refusal);
			RefuseWhileImporting(library, refusal);
			if (!library.StartTidy(undo))
			{
				throw RefusedException.Conflict($"{refusal}: kura is tidying it, or putting its files back, already.");
			}
		}
	}

	public async Task KeepSortedAsync(Library library, string refusal, CancellationToken cancellation)
	{
		using var turn = await TakeTurnAsync(cancellation);
		RefuseUnlessCurrent(library, refusal);
		if (library.Status.Tidy.TidiedAt is null)
		{
			throw RefusedException.Conflict($"{refusal}: tidy it first, to see what kura would move.");
		}

		RefuseWhileTidying(library, refusal, "it");
		RefuseWhileImporting(library, refusal);
		await library.SetKeepSortedAsync(true, cancellation);
	}

	public async Task<T> ChangeCategoriesAsync<T>(
		Library library,
		string refusal,
		Func<Task<bool>> changesPlaces,
		Func<Task<T>> change,
		CancellationToken cancellation)
	{
		using var turn = await TakeTurnAsync(cancellation);
		RefuseUnlessCurrent(library, refusal);
		if (library.Tidying && await changesPlaces())
		{
			RefuseWhileTidying(library, refusal);
		}

		return await change();
	}

	public async Task<Lease> BeginRestoreAsync(string refusal, CancellationToken cancellation)
	{
		using var turn = await TakeTurnAsync(cancellation);
		lock (_state)
		{
			var library = _library ?? throw LibraryService.NoSuchLibrary();
			RefuseWhileTidying(library, refusal);
			RefuseWhileImporting(library, refusal, "the library's");
			if (_restored is not null)
			{
				throw RefusedException.Conflict($"{refusal}: kura is restoring one already. Try again once that's done.");
			}

			_restored = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			return new Lease(library, EndRestore);
		}
	}

	public void RefuseWhileRestoring(string refusal)
	{
		if (Restoring is not null)
		{
			throw RestoreUnderWay(refusal, "the library");
		}
	}

	public static void RefuseWhileImporting(Library library, string refusal, string whose = "its")
	{
		if (library.Importing)
		{
			throw RefusedException.Conflict($"{refusal}: kura is importing {whose} folders. Try again once that's done.");
		}
	}

	private static void RefuseWhileTidying(Library library, string refusal, string what = "the library")
	{
		if (library.Tidying)
		{
			throw RefusedException.Conflict($"{refusal}: kura is tidying {what}, or putting its files back. Try again once that's done.");
		}
	}

	private static RefusedException RestoreUnderWay(string refusal, string what) =>
		RefusedException.Conflict($"{refusal}: kura is restoring a snapshot of {what}. Try again once that's done.");

	private void RefuseUnlessCurrent(Library library, string refusal)
	{
		if (!ReferenceEquals(Current(refusal), library))
		{
			throw RefusedException.Conflict($"{refusal}: the library changed meanwhile. Try again.");
		}
	}

	private Library Current(string refusal)
	{
		lock (_state)
		{
			var library = _library ?? throw LibraryService.NoSuchLibrary();
			RefuseWhileRestoring(refusal);
			return library;
		}
	}

	private async Task<Turn> TakeTurnAsync(CancellationToken cancellation)
	{
		await _turn.WaitAsync(cancellation);
		return new Turn(_turn);
	}

	private void EndImportStarting()
	{
		lock (_state)
		{
			_importsStarting--;
		}
	}

	private void EndRestore()
	{
		TaskCompletionSource restored;
		lock (_state)
		{
			restored = _restored!;
			_restored = null;
		}

		restored.SetResult();
	}

	public sealed class Lease(Library library, Action end) : IDisposable
	{
		private int _ended;

		public Library Library { get; } = library;

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _ended, 1) == 0)
			{
				end();
			}
		}
	}

	private sealed class Turn(SemaphoreSlim turn) : IDisposable
	{
		public void Dispose() => turn.Release();
	}
}
