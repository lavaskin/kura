namespace Kura.Libraries;

public sealed class LibraryChanges
{
	private TaskCompletionSource _next = new(TaskCreationOptions.RunContinuationsAsynchronously);

	public Task Next => Volatile.Read(ref _next).Task;

	public void Notify() =>
		Interlocked.Exchange(ref _next, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult();
}
