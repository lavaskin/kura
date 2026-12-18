using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace Kura.Indexing;

public sealed class BackgroundWork : IDisposable
{
	private const int PrioProcess = 0;
	private const int Lowest = 19;

	private readonly BlockingCollection<Action> _queue = [];
	private readonly PauseGate _pause;

	public BackgroundWork(PauseGate pause)
	{
		_pause = pause;
		for (int i = 0; i < Threads; i++)
		{
			new Thread(Work) { IsBackground = true, Name = $"kura-indexing-{i + 1}" }.Start();
		}
	}

	public static int Threads { get; } = Math.Clamp(Environment.ProcessorCount / 2, 1, 4);

	public Task<T> Run<T>(Func<T> work, CancellationToken cancellation)
	{
		var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
		int claimed = 0;
		var unqueued = cancellation.Register(() =>
		{
			if (Interlocked.Exchange(ref claimed, 1) == 0)
			{
				done.TrySetCanceled(cancellation);
			}
		});
		try
		{
			_queue.Add(() =>
			{
				unqueued.Dispose();
				if (Interlocked.Exchange(ref claimed, 1) == 1)
				{
					return;
				}

				try
				{
					_pause.WaitWhilePaused(cancellation);
					done.TrySetResult(work());
				}
				catch (OperationCanceledException)
				{
					done.TrySetCanceled(cancellation);
				}
				catch (Exception e)
				{
					done.TrySetException(e);
				}
			});
		}
		catch (InvalidOperationException)
		{
			unqueued.Dispose();
			done.TrySetCanceled(cancellation);
		}

		return done.Task;
	}

	public void Dispose() => _queue.CompleteAdding();

	private void Work()
	{
		if (OperatingSystem.IsLinux())
		{
			_ = setpriority(PrioProcess, 0, Lowest);
		}

		foreach (var work in _queue.GetConsumingEnumerable())
		{
			work();
		}
	}

	[DllImport("libc")]
	private static extern int setpriority(int which, int who, int priority);
}
