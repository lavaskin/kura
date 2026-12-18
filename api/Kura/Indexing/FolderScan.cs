using System.IO.Enumeration;

namespace Kura.Indexing;

public sealed record DiskFile(string Path, long Size, DateTime Modified);

public static class FolderScan
{
	private static readonly EnumerationOptions Options = new()
	{
		RecurseSubdirectories = true,
		IgnoreInaccessible = true,
		AttributesToSkip = FileAttributes.ReparsePoint,
	};

	public static Dictionary<string, DiskFile> All(string root)
	{
		var found = new Dictionary<string, DiskFile>(StringComparer.Ordinal);
		AddFolder(root, root, found);
		return found;
	}

	public static Dictionary<string, DiskFile> Paths(string root, IEnumerable<string> relativePaths)
	{
		var found = new Dictionary<string, DiskFile>(StringComparer.Ordinal);
		foreach (string relative in relativePaths)
		{
			string full = Path.Combine(root, relative);
			var info = new FileInfo(full);
			if (info.LinkTarget is not null)
			{
				continue;
			}

			if (Directory.Exists(full))
			{
				AddFolder(root, full, found);
			}
			else if (info.Exists && IndexableFiles.KindOf(relative) is not null)
			{
				found[relative] = new DiskFile(relative, info.Length, info.LastWriteTimeUtc);
			}
		}

		return found;
	}

	public static bool InScope(string path, IReadOnlyCollection<string> scopes) =>
		scopes.Any(scope => path == scope || (path.StartsWith(scope, StringComparison.Ordinal) && path.Length > scope.Length && path[scope.Length] == '/'));

	private static void AddFolder(string root, string folder, Dictionary<string, DiskFile> found)
	{
		var files = new FileSystemEnumerable<DiskFile>(
			folder,
			(ref FileSystemEntry entry) => new DiskFile(
				Path.GetRelativePath(root, entry.ToFullPath()),
				entry.Length,
				entry.LastWriteTimeUtc.UtcDateTime),
			Options)
		{
			ShouldIncludePredicate = (ref FileSystemEntry entry) =>
				!entry.IsDirectory && !IndexableFiles.IsHidden(entry.FileName) && IndexableFiles.KindOf(entry.FileName.ToString()) is not null,
			ShouldRecursePredicate = (ref FileSystemEntry entry) => !IndexableFiles.IsHidden(entry.FileName),
		};

		foreach (var file in files)
		{
			found[file.Path] = file;
		}
	}
}
