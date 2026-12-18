using System.Diagnostics;

namespace Kura.Indexing;

public sealed record ProcessResult(int ExitCode, byte[] Output, string Errors);

public static class Processes
{
	public static ProcessResult? Run(string file, IEnumerable<string> arguments, TimeSpan timeout)
	{
		var start = new ProcessStartInfo(file)
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
		};
		foreach (string argument in arguments)
		{
			start.ArgumentList.Add(argument);
		}

		using var process = Process.Start(start)!;
		using var output = new MemoryStream();
		var copying = process.StandardOutput.BaseStream.CopyToAsync(output);
		var errors = process.StandardError.ReadToEndAsync();
		if (!process.WaitForExit(timeout))
		{
			process.Kill(entireProcessTree: true);
			process.WaitForExit();
			copying.Wait();
			return null;
		}

		copying.Wait();
		return new ProcessResult(process.ExitCode, output.ToArray(), errors.Result);
	}
}
