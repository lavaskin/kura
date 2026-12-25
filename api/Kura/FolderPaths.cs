using System.Runtime.InteropServices;
using System.Text;

namespace Kura;

public static class FolderPaths
{
	private const string LocalFile = "file://";

	public static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

	public static string ExpandHome(string path, string home) =>
		path == "~" ? home
		: path.StartsWith("~/", StringComparison.Ordinal) ? Path.Join(home, path[1..])
		: path;

	public static string? FromTyped(string typed)
	{
		if (Resolve(typed.TrimStart()) is { } untrimmed && Path.Exists(untrimmed))
		{
			return untrimmed;
		}

		return Resolve(typed.Trim());
	}

	private static string? Resolve(string raw)
	{
		string path = ExpandHome(raw, Home);
		return Path.IsPathFullyQualified(path) ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)) : null;
	}

	public static string UriEscaped(string path) => string.Join('/', path.Split('/').Select(Uri.EscapeDataString));

	public static string FileUri(string path) => LocalFile + UriEscaped(path);

	public static string? FromFileUri(string uri) => uri.StartsWith($"{LocalFile}/", StringComparison.Ordinal)
		? Uri.UnescapeDataString(uri[LocalFile.Length..])
		: null;

	public static bool IsWithin(string path, string folder) =>
		path == folder || Contains(folder, path);

	public static bool Contains(string folder, string path) =>
		path.Length > folder.Length
		&& path.StartsWith(folder, StringComparison.Ordinal)
		&& (folder.EndsWith('/') || path[folder.Length] == '/');

	public static string Real(string path)
	{
		if (OperatingSystem.IsWindows())
		{
			return path;
		}

		nint resolved = realpath(Encoding.UTF8.GetBytes($"{path}\0"), 0);
		if (resolved == 0)
		{
			return path;
		}

		try
		{
			return Marshal.PtrToStringUTF8(resolved) ?? path;
		}
		finally
		{
			free(resolved);
		}
	}

	[DllImport("libc")]
	private static extern nint realpath(byte[] path, nint resolved);

	[DllImport("libc")]
	private static extern void free(nint pointer);
}
