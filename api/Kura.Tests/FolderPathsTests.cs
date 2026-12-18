namespace Kura.Tests;

public sealed class FolderPathsTests
{
	[Theory]
	[InlineData("~", "/home/someone")]
	[InlineData("~/Pictures", "/home/someone/Pictures")]
	[InlineData("~someone/Pictures", "~someone/Pictures")]
	[InlineData("/srv/~/Pictures", "/srv/~/Pictures")]
	public void Only_a_leading_tilde_on_its_own_or_before_a_slash_is_the_home_folder(string path, string expanded) =>
		Assert.Equal(expanded, FolderPaths.ExpandHome(path, "/home/someone"));

	[Theory]
	[InlineData("/a/b", "/a/b/c", true)]
	[InlineData("/a/b", "/a/bc", false)]
	[InlineData("/a/b", "/a/b", false)]
	[InlineData("/", "/a", true)]
	[InlineData("art", "art/cats/1.png", true)]
	[InlineData("art", "artwork/1.png", false)]
	public void A_path_is_inside_a_folder_only_below_one_of_its_slashes(string folder, string path, bool inside) =>
		Assert.Equal(inside, FolderPaths.Contains(folder, path));
}
