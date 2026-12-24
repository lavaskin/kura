using Kura.Indexing;
using Microsoft.Extensions.Logging;

namespace Kura.Tests.Integration;

public sealed class WaitingMediaReader(Ffmpeg ffmpeg, ILogger<MediaReader> logger) : MediaReader(ffmpeg, logger)
{
	private readonly ManualResetEventSlim _released = new(initialState: true);
	private TaskCompletionSource<FileReading>? _holding;
	private string? _holdPath;

	public Task<FileReading> Holding => _holding?.Task ?? throw new InvalidOperationException("Call HoldOn first.");

	public void HoldOn(string relativePath)
	{
		_holdPath = relativePath;
		_holding = new(TaskCreationOptions.RunContinuationsAsynchronously);
		_released.Reset();
	}

	public void Release() => _released.Set();

	public override FileReading Read(string root, DiskFile file, Thumbnails thumbnails, Func<string, bool> isKnown)
	{
		var reading = base.Read(root, file, thumbnails, isKnown);
		if (Interlocked.CompareExchange(ref _holdPath, null, file.Path) == file.Path)
		{
			_holding!.TrySetResult(reading);
			_released.Wait();
		}

		return reading;
	}
}
