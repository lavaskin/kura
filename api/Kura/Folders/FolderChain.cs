using Kura.Libraries;

namespace Kura.Folders;

public static class FolderChain
{
	public static bool InTheWay(DirectoryInfo folder) => folder.LinkTarget is not null || (!folder.Exists && File.Exists(folder.FullName));

	public static void Make(Library library, string folder, ISet<string>? made = null)
	{
		foreach (string link in LibraryFolders.Chain(folder).Skip(1))
		{
			var info = new DirectoryInfo(library.PathOf(link));
			if (InTheWay(info))
			{
				throw new InTheWayException(link);
			}

			if (!info.Exists)
			{
				info.Create();
				made?.Add(link);
			}
		}
	}
}
