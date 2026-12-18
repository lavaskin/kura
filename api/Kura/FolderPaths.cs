namespace Kura;

public static class FolderPaths
{
	public static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

	public static string ExpandHome(string path, string home) =>
		path == "~" ? home
		: path.StartsWith("~/", StringComparison.Ordinal) ? Path.Join(home, path[1..])
		: path;

	public static bool IsWithin(string path, string folder) =>
		path == folder || Contains(folder, path);

	public static bool Contains(string folder, string path) =>
		path.Length > folder.Length
		&& path.StartsWith(folder, StringComparison.Ordinal)
		&& (folder.EndsWith('/') || path[folder.Length] == '/');
}
