using Microsoft.Extensions.Options;

namespace Kura.Indexing;

public sealed class PauseGate(IOptions<KuraOptions> options, TimeProvider time, ILogger<PauseGate> logger)
{
	public static readonly TimeSpan DefaultCheckEvery = TimeSpan.FromSeconds(2);
	private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(10);

	private readonly string? _command = string.IsNullOrWhiteSpace(options.Value.PauseCommand) ? null : options.Value.PauseCommand;
	private readonly TimeSpan _checkEvery = options.Value.PauseCheckEvery ?? DefaultCheckEvery;
	private readonly Lock _checking = new();
	private long _checkedAt;
	private bool _checked;

	public event Action? Changed;

	public bool Paused { get; private set; }

	public void WaitWhilePaused(CancellationToken cancellation)
	{
		while (ShouldPause())
		{
			cancellation.WaitHandle.WaitOne(_checkEvery);
			cancellation.ThrowIfCancellationRequested();
		}
	}

	private bool ShouldPause()
	{
		if (_command is null)
		{
			return false;
		}

		lock (_checking)
		{
			if (_checked && time.GetElapsedTime(_checkedAt) < _checkEvery)
			{
				return Paused;
			}

			bool paused = CommandSaysWait(_command);
			_checked = true;
			_checkedAt = time.GetTimestamp();
			if (paused != Paused)
			{
				Paused = paused;
				logger.LogInformation(paused ? "Indexing paused: the pause command says to wait." : "Indexing resumed.");
				Changed?.Invoke();
			}

			return paused;
		}
	}

	private bool CommandSaysWait(string command)
	{
		try
		{
			if (Processes.Run("sh", ["-c", command], CommandTimeout) is not { } result)
			{
				logger.LogWarning("The pause command took longer than {Timeout} to answer, so indexing carries on.", CommandTimeout);
				return false;
			}

			return result.ExitCode == 0;
		}
		catch (Exception e)
		{
			logger.LogWarning(e, "The pause command couldn't be run, so indexing carries on.");
			return false;
		}
	}
}
