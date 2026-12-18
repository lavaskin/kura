using System.Diagnostics;

namespace Kura.Tests.Integration;

public sealed class SessionBus : IDisposable
{
	private readonly TempFolder _folder = new();
	private readonly Process? _daemon;
	private bool _stopped;

	public SessionBus()
	{
		try
		{
			string config = Path.Combine(_folder.Path, "bus.conf");
			File.WriteAllText(config, $"""
				<busconfig>
				  <type>session</type>
				  <listen>unix:path={Path.Combine(_folder.Path, "bus")}</listen>
				  <auth>EXTERNAL</auth>
				  <policy context="default">
				    <allow send_destination="*" eavesdrop="true"/>
				    <allow eavesdrop="true"/>
				    <allow own="*"/>
				  </policy>
				</busconfig>
				""");
			var start = new ProcessStartInfo("dbus-daemon", ["--config-file", config, "--nofork", "--print-address"])
			{
				RedirectStandardOutput = true,
				UseShellExecute = false,
			};
			_daemon = Process.Start(start)!;
			Address = _daemon.StandardOutput.ReadLine() is { Length: > 0 } address
				? address
				: throw new InvalidOperationException("dbus-daemon didn't start a bus for the test.");
		}
		catch
		{
			Dispose();
			throw;
		}
	}

	public string Address { get; }

	public void Dispose()
	{
		if (_stopped)
		{
			return;
		}

		_stopped = true;
		if (_daemon is not null)
		{
			_daemon.Kill();
			_daemon.WaitForExit();
			_daemon.Dispose();
		}

		_folder.Dispose();
	}
}
