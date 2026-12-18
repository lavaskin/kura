using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace Kura.Indexing;

public sealed record VideoInfo(int Width, int Height, double? DurationSeconds);

public sealed class Ffmpeg
{
	private const string Missing = "kura needs ffmpeg to read this kind of file, and it isn't installed.";
	private const string NoVideo = "The file has no video in it.";
	private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(2);

	public VideoInfo Probe(string path)
	{
		byte[] output = Run("ffprobe",
			["-v", "error", "-select_streams", "v:0",
			"-show_entries", "stream=width,height:stream_side_data=rotation:format=duration",
			"-of", "json", path]);

		using var json = JsonDocument.Parse(output);
		if (!json.RootElement.TryGetProperty("streams", out var streams) || streams.GetArrayLength() == 0)
		{
			throw new UnreadableException(NoVideo, inFile: true);
		}

		var stream = streams[0];
		int width = stream.TryGetProperty("width", out var w) ? w.GetInt32() : 0;
		int height = stream.TryGetProperty("height", out var h) ? h.GetInt32() : 0;
		if (width <= 0 || height <= 0)
		{
			throw new UnreadableException(NoVideo, inFile: true);
		}

		bool turned = Math.Abs(Rotation(stream)) % 180 == 90;
		return new VideoInfo(turned ? height : width, turned ? width : height, Duration(json.RootElement));
	}

	public byte[] Frame(string path, double atSeconds = 0)
	{
		byte[] frame = Run("ffmpeg", FrameArguments(path, atSeconds));
		if (frame.Length == 0 && atSeconds > 0)
		{
			frame = Run("ffmpeg", FrameArguments(path, 0));
		}

		return frame.Length > 0 ? frame : throw UnreadableException.Corrupt($"ffmpeg found no frame in {path}");
	}

	private static string[] FrameArguments(string path, double atSeconds) =>
		["-v", "error", "-nostdin", "-threads", "1",
		"-ss", atSeconds.ToString("0.###", CultureInfo.InvariantCulture), "-i", path,
		"-frames:v", "1", "-an", "-threads", "1", "-f", "image2pipe", "-c:v", "png", "-"];

	private static int Rotation(JsonElement stream)
	{
		if (!stream.TryGetProperty("side_data_list", out var sideData))
		{
			return 0;
		}

		foreach (var data in sideData.EnumerateArray())
		{
			if (data.TryGetProperty("rotation", out var rotation) && rotation.TryGetInt32(out int degrees))
			{
				return degrees;
			}
		}

		return 0;
	}

	private static double? Duration(JsonElement root) =>
		root.TryGetProperty("format", out var format)
		&& format.TryGetProperty("duration", out var duration)
		&& double.TryParse(duration.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds)
		&& seconds > 0
			? seconds
			: null;

	private static byte[] Run(string tool, IEnumerable<string> arguments)
	{
		var start = new ProcessStartInfo(tool)
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
		};
		foreach (string argument in arguments)
		{
			start.ArgumentList.Add(argument);
		}

		Process process;
		try
		{
			process = Process.Start(start) ?? throw new UnreadableException(Missing, inFile: false);
		}
		catch (Win32Exception)
		{
			throw new UnreadableException(Missing, inFile: false);
		}

		using (process)
		{
			using var output = new MemoryStream();
			var copying = process.StandardOutput.BaseStream.CopyToAsync(output);
			var errors = process.StandardError.ReadToEndAsync();
			if (!process.WaitForExit(Timeout))
			{
				process.Kill(entireProcessTree: true);
				throw new UnreadableException("ffmpeg took too long to read the file.", inFile: false);
			}

			copying.Wait();
			if (process.ExitCode != 0)
			{
				throw UnreadableException.Corrupt($"{tool} exited with {process.ExitCode}: {errors.Result.Trim()}");
			}

			return output.ToArray();
		}
	}
}
