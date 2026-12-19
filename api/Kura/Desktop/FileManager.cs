using System.ComponentModel;
using Kura.Http;

namespace Kura.Desktop;

public sealed class FileManager(IConfiguration configuration, ILogger<FileManager> logger)
{
	private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

	public async Task ShowAsync(string path)
	{
		string? bus = configuration[FolderPicker.SessionBusSetting];
		if (string.IsNullOrWhiteSpace(bus))
		{
			throw Refused("kura isn't running in a desktop session.");
		}

		string uri = FolderPaths.FileUri(path);
		ProcessResult? result;
		try
		{
			result = await Task.Run(() => Processes.Run(
				"dbus-send",
				[$"--bus={bus}", "--print-reply", "--reply-timeout=5000", "--dest=org.freedesktop.FileManager1",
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
