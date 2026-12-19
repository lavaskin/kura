using System.IO.Enumeration;
using Kura.Folders;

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

	public static Dictionary<string, int> Folders(string root)
	{
		var counts = new Dictionary<string, int>(StringComparer.Ordinal) { [LibraryFolders.Root] = 0 };
		var entries = new FileSystemEnumerable<(string Path, bool Folder)>(
			root,
			(ref FileSystemEntry entry) => (Path.GetRelativePath(root, entry.ToFullPath()), entry.IsDirectory),
			Options)
		{
			ShouldIncludePredicate = (ref FileSystemEntry entry) =>
				!IndexableFiles.IsHidden(entry.FileName) && (entry.IsDirectory || IndexableFiles.KindOf(entry.FileName.ToString()) is not null),
			ShouldRecursePredicate = (ref FileSystemEntry entry) => !IndexableFiles.IsHidden(entry.FileName),
		};

		foreach (var (path, folder) in entries)
		{
			if (folder)
			{
				counts.TryAdd(path, 0);
			}
			else
			{
				string parent = LibraryFolders.FolderOf(path);
				counts[parent] = counts.GetValueOrDefault(parent) + 1;
			}
		}

		return counts;
	}

	public static bool InScope(string path, IReadOnlyCollection<string> scopes) =>
		scopes.Any(scope => FolderPaths.IsWithin(path, scope));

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
