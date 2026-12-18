namespace Kura.Tests.Integration;

public sealed class WatchingTests : LibraryFolderTest
{
	[Fact]
	public async Task A_file_added_while_kura_watches_the_folder_appears_within_a_few_seconds()
	{
		TestMedia.Image(LibraryFolder, "already.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);

		TestMedia.Image(LibraryFolder, "new folder/arrived.png", 2);

		var images = await kura.ImagesWhen(library.Id, images => images.Count == 2, "the new file");
		Assert.Equal("arrived.png", images[0].FileName);
	}

	[Fact]
	public async Task A_file_whose_contents_change_becomes_the_image_of_its_new_contents()
	{
		TestMedia.Image(LibraryFolder, "changing.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		var before = (await kura.ImagesWhen(library.Id, images => images.Count == 1, "the image")).Single();

		TestMedia.Image(LibraryFolder, "changing.png", 2, 80, 60);

		var after = (await kura.ImagesWhen(library.Id, images => images.SingleOrDefault()?.Id != before.Id, "the new contents")).Single();
		Assert.Equal((80, 60), (after.Width, after.Height));
	}
}
