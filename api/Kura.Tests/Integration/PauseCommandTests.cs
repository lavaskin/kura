namespace Kura.Tests.Integration;

public sealed class PauseCommandTests : LibraryFolderTest
{
	[Fact]
	public async Task Nothing_is_indexed_while_the_pause_command_says_to_wait()
	{
		string waiting = Path.Combine(ConfigFolder, "game-running");
		File.WriteAllText(waiting, "");
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start($"test -e '{waiting}'");

		var library = await kura.AddLibrary(LibraryFolder);
		library = await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Indexing?.Paused == true, "indexing to pause");

		Assert.Equal(0, library.ImageCount);
		File.Delete(waiting);
		await kura.Indexed(library.Id, 1);
	}
}
