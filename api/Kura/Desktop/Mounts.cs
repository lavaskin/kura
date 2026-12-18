using System.Text.RegularExpressions;

namespace Kura.Desktop;

public static partial class Mounts
{
	private const string MountInfo = "/proc/self/mountinfo";
	private const int MountPointField = 4;

	public static string? MountPointOf(string path) =>
		File.Exists(MountInfo) ? MountPointOf(FolderPaths.Real(path), File.ReadLines(MountInfo)) : null;

	public static string? MountPointOf(string realPath, IEnumerable<string> mountInfo)
	{
		string? found = null;
		foreach (string line in mountInfo)
		{
			string[] fields = line.Split(' ');
			if (fields.Length <= MountPointField)
			{
				continue;
			}

			string mountPoint = Escaped().Replace(fields[MountPointField], m => ((char)Convert.ToInt32(m.Groups[1].Value, 8)).ToString());
			if (FolderPaths.IsWithin(realPath, mountPoint) && mountPoint.Length > (found?.Length ?? -1))
			{
				found = mountPoint;
			}
		}

		return found;
	}

	[GeneratedRegex(@"\\([0-7]{3})")]
	private static partial Regex Escaped();
}
