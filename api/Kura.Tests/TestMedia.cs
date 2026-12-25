using System.Diagnostics;
using NetVips;

namespace Kura.Tests;

public static class TestMedia
{
	private static readonly TimeSpan Settled = TimeSpan.FromSeconds(5);

	public static string Image(string folder, string relativePath, int seed, int width = 64, int height = 48)
	{
		string path = Prepare(folder, relativePath);
		using var colour = NetVips.Image.Black(width, height, bands: 3) + new double[] { seed * 37 % 256, seed * 91 % 256, seed * 53 % 256 };
		using var image = colour.Cast(Enums.BandFormat.Uchar);
		image.WriteToFile(path);
		return Settle(path);
	}

	public static string Picture(string folder, string relativePath, int seed, int width = 320, int height = 240)
	{
		string path = Prepare(folder, relativePath);
		var bands = Enumerable.Range(0, 3).Select(band => NetVips.Image.Gaussnoise(16, 12, sigma: 60, mean: 128, seed: (seed * 3) + band)).ToArray();
		using var noise = bands[0].Bandjoin(bands[1..]);
		using var sized = noise.Resize(width / 16.0, vscale: height / 12.0, kernel: Enums.Kernel.Cubic);
		using var image = sized.Cast(Enums.BandFormat.Uchar);
		image.WriteToFile(path);
		foreach (var band in bands)
		{
			band.Dispose();
		}

		return Settle(path);
	}

	public static string AnimatedGif(string folder, string relativePath, int frames = 3) =>
		Ffmpeg(folder, relativePath, "-f", "lavfi", "-i", $"testsrc=duration={frames / 5.0:0.0}:size=64x48:rate=5");

	public static string AnimatedAvif(string folder, string relativePath, int frames = 3) =>
		Ffmpeg(folder, relativePath, "-f", "lavfi", "-i", $"testsrc=duration={frames / 5.0:0.0}:size=64x48:rate=5", "-c:v", "libaom-av1", "-cpu-used", "8");

	public static string Bitmap(string folder, string relativePath, int width, int height) =>
		Ffmpeg(folder, relativePath, "-f", "lavfi", "-i", $"color=c=teal:s={width}x{height}", "-frames:v", "1");

	public static string Video(string folder, string relativePath, int seconds, int width = 64, int height = 48) =>
		Ffmpeg(folder, relativePath, "-f", "lavfi", "-i", $"testsrc=duration={seconds}:size={width}x{height}:rate=10", "-pix_fmt", "yuv420p");

	public static string Truncated(string folder, string relativePath, int seed)
	{
		string path = Image(folder, relativePath, seed, 256, 256);
		byte[] bytes = File.ReadAllBytes(path);
		File.WriteAllBytes(path, bytes[..(bytes.Length / 2)]);
		return Settle(path);
	}

	public static string Garbage(string folder, string relativePath)
	{
		string path = Prepare(folder, relativePath);
		File.WriteAllBytes(path, [.. Enumerable.Range(0, 4096).Select(i => (byte)(i * 7))]);
		return Settle(path);
	}

	private static string Ffmpeg(string folder, string relativePath, params string[] input)
	{
		string path = Prepare(folder, relativePath);
		var start = new ProcessStartInfo("ffmpeg") { RedirectStandardError = true };
		foreach (string argument in (string[])["-v", "error", "-nostdin", "-y", .. input, path])
		{
			start.ArgumentList.Add(argument);
		}

		using var process = Process.Start(start)!;
		string errors = process.StandardError.ReadToEnd();
		process.WaitForExit();
		Assert.True(process.ExitCode == 0, $"ffmpeg couldn't make {relativePath}: {errors}");
		return Settle(path);
	}

	private static string Settle(string path)
	{
		File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path) - Settled);
		return path;
	}

	private static string Prepare(string folder, string relativePath)
	{
		string path = Path.Combine(folder, relativePath);
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		return path;
	}
}
