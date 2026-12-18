namespace Kura.Tests.Integration;

public sealed class MovedAndMissingFileTests : LibraryFolderTest
{
	[Fact]
	public async Task A_moved_and_renamed_file_keeps_its_image()
	{
		string original = TestMedia.Image(LibraryFolder, "inbox/IMG_0001.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		var before = (await kura.ImagesWhen(library.Id, images => images.Count == 1, "the image")).Single();

		Directory.CreateDirectory(Path.Combine(LibraryFolder, "sorted"));
		File.Move(original, Path.Combine(LibraryFolder, "sorted", "renamed.png"));

		var after = (await kura.ImagesWhen(library.Id, images => images.SingleOrDefault()?.FileName == "renamed.png", "the renamed file")).Single();
		Assert.Equal(before.Id, after.Id);
		Assert.Empty(await kura.Unreadable(library.Id));
	}

	[Fact]
	public async Task An_image_whose_files_are_all_gone_leaves_the_grid_and_comes_back_with_a_copy()
	{
		string original = TestMedia.Image(LibraryFolder, "only.png", 1);
		byte[] contents = await File.ReadAllBytesAsync(original);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		var image = (await kura.ImagesWhen(library.Id, images => images.Count == 1, "the image")).Single();

		File.Delete(original);
		await kura.ImagesWhen(library.Id, images => images.Count == 0, "the image to leave the grid");
		await File.WriteAllBytesAsync(Path.Combine(LibraryFolder, "restored.png"), contents);

		var restored = (await kura.ImagesWhen(library.Id, images => images.Count == 1, "the copy")).Single();
		Assert.Equal((image.Id, "restored.png"), (restored.Id, restored.FileName));
	}
}
