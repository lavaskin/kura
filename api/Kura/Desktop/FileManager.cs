using System.ComponentModel;
using Kura.Http;
using Kura.Indexing;

namespace Kura.Desktop;

public sealed class FileManager(ILogger<FileManager> logger)
{
	private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

	public async Task ShowAsync(string path)
	{
		string uri = "file://" + string.Join('/', path.Split('/').Select(Uri.EscapeDataString));
		ProcessResult? result;
		try
		{
			result = await Task.Run(() => Processes.Run(
				"dbus-send",
				["--session", "--print-reply", "--reply-timeout=5000", "--dest=org.freedesktop.FileManager1",
				"/org/freedesktop/FileManager1", "org.freedesktop.FileManager1.ShowItems", $"array:string:{uri}", "string:"],
				Timeout));
		}
		catch (Win32Exception)
		{
			throw Refused("dbus-send isn't installed, and kura asks the file manager through it.");
		}

		if (result is not { ExitCode: 0 })
		{
			logger.LogWarning("The file manager didn't show {Path}: {Errors}", path, result?.Errors.Trim() ?? "dbus-send took too long");
			throw Refused("no file manager answered.");
		}
	}

	private static RefusedException Refused(string reason) =>
		new(StatusCodes.Status502BadGateway, $"Couldn't show it in its folder: {reason}");
}
