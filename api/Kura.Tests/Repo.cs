namespace Kura.Tests;

public static class Repo
{
	public static string PathOf(string relativePath)
	{
		var folder = new DirectoryInfo(AppContext.BaseDirectory);
		while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "package.json")))
		{
			folder = folder.Parent;
		}

		Assert.NotNull(folder);
		return Path.Combine(folder.FullName, relativePath);
	}
}
