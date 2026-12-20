using Kura.Desktop;
using Microsoft.Extensions.Options;

namespace Kura.Tests.Integration;

public sealed class WaitingTrash(IOptions<KuraOptions> options, TimeProvider time) : Trash(options, time)
{
	private readonly TaskCompletionSource _holding = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly ManualResetEventSlim _released = new();
	private int _movesLeft = -1;

	public Task Holding => _holding.Task;

	public void HoldAfter(int moves) => Volatile.Write(ref _movesLeft, moves);

	public void Release() => _released.Set();

	public override string Send(string path)
	{
		string trashed = base.Send(path);
		if (Interlocked.Decrement(ref _movesLeft) == 0)
		{
			_holding.SetResult();
			_released.Wait();
		}

		return trashed;
	}
}
