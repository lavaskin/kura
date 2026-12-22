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

	public static string PathOf(string folder, string fileName, int copy = 0)
	{
		string named = copy == 0 ? fileName : $"{Path.GetFileNameWithoutExtension(fileName)} ({copy}){Path.GetExtension(fileName)}";
		return folder == Root ? named : $"{folder}/{named}";
	}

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
