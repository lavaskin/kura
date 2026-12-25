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

	public bool ImportStarting => Volatile.Read(ref _importsStarting) > 0;

	public void Use(Library library)
	{
		lock (_state)
		{
			_library = library;
		}
	}

	public void Remove(Action remove)
	{
		lock (_state)
		{
			if (_restored is not null)
			{
				throw RestoreUnderWay("Couldn't remove the library", "it");
			}

			remove();
			_library = null;
		}
	}

	public async Task<T> TakeTurnAsync<T>(Func<Task<T>> work, CancellationToken cancellation)
	{
		await _turn.WaitAsync(cancellation);
		try
		{
			return await work();
		}
		finally
		{
			_turn.Release();
		}
	}

	public Task<Lease> BeginImportAsync(string refusal, CancellationToken cancellation) => TakeTurnAsync(
		() =>
		{
			var library = Current();
			RefuseWhileRestoring(refusal);
			if (library.Status.State != LibraryState.Ready)
			{
				throw RefusedException.Conflict(library.Status.Error ?? $"{refusal}: the library isn't ready.");
			}

			RefuseWhileTidying(refusal);
			Interlocked.Increment(ref _importsStarting);
			return Task.FromResult(new Lease(library, () => Interlocked.Decrement(ref _importsStarting)));
		},
		cancellation);

	public Task StartTidyAsync(Library library, bool undo, string refusal, CancellationToken cancellation) => TakeTurnAsync(
		() =>
		{
			RefuseWhileRestoring(refusal);
			RefuseUnlessCurrent(library, refusal);
			RefuseWhileImporting(refusal);
			return library.StartTidy(undo)
				? Task.FromResult(true)
				: throw RefusedException.Conflict($"{refusal}: kura is tidying it, or putting its files back, already.");
		},
		cancellation);

	public Task KeepSortedAsync(Library library, string refusal, CancellationToken cancellation) => TakeTurnAsync(
		async () =>
		{
			RefuseWhileRestoring(refusal);
			RefuseUnlessCurrent(library, refusal);
			if (library.Status.Tidy.TidiedAt is null)
			{
				throw RefusedException.Conflict($"{refusal}: tidy it first, to see what kura would move.");
			}

			RefuseWhileTidying(refusal, "it");
			RefuseWhileImporting(refusal);
			await library.SetKeepSortedAsync(true, cancellation);
			return true;
		},
		cancellation);

	public Task<Lease> BeginRestoreAsync(string refusal, CancellationToken cancellation) => TakeTurnAsync(
		() =>
		{
			RefuseWhileTidying(refusal);
			RefuseWhileImporting(refusal, "the library's");
			var restored = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			lock (_state)
			{
				if (_restored is not null)
				{
					throw RefusedException.Conflict($"{refusal}: kura is restoring one already. Try again once that's done.");
				}

				var library = Current();
				_restored = restored;
				return Task.FromResult(new Lease(library, () => EndRestore(restored)));
			}
		},
		cancellation);

	public void RefuseWhileRestoring(string refusal)
	{
		if (Restoring is not null)
		{
			throw RestoreUnderWay(refusal, "the library");
		}
	}

	public void RefuseWhileTidying(string refusal, string what = "the library")
	{
		if (Current().Tidying)
		{
			throw RefusedException.Conflict($"{refusal}: kura is tidying {what}, or putting its files back. Try again once that's done.");
		}
	}

	public void RefuseWhileImporting(string refusal, string whose = "its")
	{
		if (Current().Importing)
		{
			throw RefusedException.Conflict($"{refusal}: kura is importing {whose} folders. Try again once that's done.");
		}
	}

	private static RefusedException RestoreUnderWay(string refusal, string what) =>
		RefusedException.Conflict($"{refusal}: kura is restoring a snapshot of {what}. Try again once that's done.");

	private void RefuseUnlessCurrent(Library library, string refusal)
	{
		lock (_state)
		{
			if (!ReferenceEquals(_library, library))
			{
				throw RefusedException.Conflict($"{refusal}: the library changed meanwhile. Try again.");
			}
		}
	}

	private Library Current()
	{
		lock (_state)
		{
			return _library ?? throw LibraryService.NoSuchLibrary();
		}
	}

	private void EndRestore(TaskCompletionSource restored)
	{
		lock (_state)
		{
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
}
