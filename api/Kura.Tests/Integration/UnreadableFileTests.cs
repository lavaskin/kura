namespace Kura.Tests.Integration;

public sealed class UnreadableFileTests : LibraryFolderTest
{
	[Fact]
	public async Task A_file_kura_cant_read_is_listed_with_the_reason_and_indexing_carries_on()
	{
		TestMedia.Image(LibraryFolder, "fine.png", 1);
		string cutOff = TestMedia.Truncated(LibraryFolder, "cut-off.png", 2);
		TestMedia.Garbage(LibraryFolder, "garbage.jpg");
		File.WriteAllBytes(Path.Combine(LibraryFolder, "empty.webp"), []);
		var kura = Start();

		var library = await kura.AddLibrary(LibraryFolder);
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l is { Indexing: null, ImageCount: 1, UnreadableCount: 3 }, "one image and three unreadable files");

		var unreadable = await kura.Unreadable(library.Id);
		Assert.Equal(["cut-off.png", "empty.webp", "garbage.jpg"], unreadable.Select(f => f.Path));
		Assert.All(unreadable, file => Assert.False(string.IsNullOrWhiteSpace(file.Reason)));

		TestMedia.Image(LibraryFolder, "cut-off.png", 2, 256, 256);
		await kura.ImagesWhen(library.Id, images => images.Count == 2, "the mended file");
		Assert.Equal(["empty.webp", "garbage.jpg"], (await kura.Unreadable(library.Id)).Select(f => f.Path));
		Assert.True(File.Exists(cutOff));
	}
}
