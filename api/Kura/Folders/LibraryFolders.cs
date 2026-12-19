namespace Kura.Folders;

public static class LibraryFolders
{
	public const string Root = "";

	public static string FolderOf(string filePath)
	{
		int slash = filePath.LastIndexOf('/');
		return slash < 0 ? Root : filePath[..slash];
	}

	public static string NameOf(string folder) => folder[(folder.LastIndexOf('/') + 1)..];

	public static string? ParentOf(string folder) => folder == Root ? null : FolderOf(folder);

	public static int DepthOf(string folder) => folder == Root ? 0 : folder.Count(c => c == '/') + 1;

	public static bool IsDirectlyIn(string filePath, string folder) => FolderOf(filePath) == folder;

	public static IReadOnlyList<string> Chain(string folder)
	{
		var chain = new List<string> { Root };
		for (int slash = folder.IndexOf('/'); slash >= 0; slash = folder.IndexOf('/', slash + 1))
		{
			chain.Add(folder[..slash]);
		}

		if (folder != Root)
		{
			chain.Add(folder);
		}

		return chain;
	}
}
