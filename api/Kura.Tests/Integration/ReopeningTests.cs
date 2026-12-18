namespace Kura.Tests.Integration;

public sealed class ReopeningTests : LibraryFolderTest
{
	[Fact]
	public async Task Reopening_a_folder_picks_up_its_database_as_it_is()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		TestMedia.Image(LibraryFolder, "b.png", 2);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		var before = await kura.ImagesWhen(library.Id, images => images.Count == 2, "both images");
		await kura.Client.DeleteAsync($"/api/libraries/{library.Id}");

		var reopened = await kura.AddLibrary(LibraryFolder);

		var after = await kura.ImagesWhen(reopened.Id, images => images.Count == 2, "both images again");
		Assert.Equal(before.Select(i => (i.Id, i.Sha256)), after.Select(i => (i.Id, i.Sha256)));
	}

	[Fact]
	public async Task Changes_made_while_kura_wasnt_running_are_caught_when_it_starts()
	{
		string moving = TestMedia.Image(LibraryFolder, "moving.png", 1);
		string leaving = TestMedia.Image(LibraryFolder, "leaving.png", 2);
		var first = Start();
		var library = await first.AddLibrary(LibraryFolder);
		var before = (await first.ImagesWhen(library.Id, images => images.Count == 2, "both images")).ToDictionary(i => i.FileName);
		await StopAsync(first);

		File.Move(moving, Path.Combine(LibraryFolder, "moved.png"));
		File.Delete(leaving);
		TestMedia.Image(LibraryFolder, "arrived.png", 3);
		var second = Start();

		var after = (await second.ImagesWhen(library.Id, images => images.Count == 2 && images.Any(i => i.FileName == "arrived.png"), "the changes")).ToDictionary(i => i.FileName);
		Assert.Equal(["arrived.png", "moved.png"], after.Keys.Order());
		Assert.Equal(before["moving.png"].Id, after["moved.png"].Id);
	}
}
