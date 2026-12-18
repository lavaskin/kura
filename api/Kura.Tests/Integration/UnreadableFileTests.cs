using System.Runtime.Versioning;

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

	[Fact]
	public async Task A_cut_off_or_corrupt_file_is_read_again_only_when_it_changes_regression_a_corrupt_file_showed_as_indexing_every_time_kura_started()
	{
		TestMedia.Garbage(LibraryFolder, "garbage.jpg");
		var first = Start();
		var library = await first.AddLibrary(LibraryFolder);
		await KuraApp.Eventually(() => first.Library(library.Id), l => l is { Indexing: null, UnreadableCount: 1 }, "the unreadable file");
		await StopAsync(first);
		string added = TestMedia.Image(LibraryFolder, "added.png", 1);
		File.SetLastWriteTimeUtc(added, File.GetLastWriteTimeUtc(added).AddMinutes(-1));
		var second = Start(pauseCommand: "true");

		var waiting = await KuraApp.Eventually(() => second.Library(library.Id), l => l.Indexing?.Paused == true, "indexing to pause");

		Assert.Equal(1, waiting.Indexing!.Found);
	}

	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task A_file_kura_wasnt_allowed_to_read_is_read_again_when_the_library_opens_though_it_hasnt_changed()
	{
		string locked = TestMedia.Image(LibraryFolder, "locked.png", 1);
		File.SetUnixFileMode(locked, UnixFileMode.None);
		var first = Start();
		var library = await first.AddLibrary(LibraryFolder);
		await KuraApp.Eventually(() => first.Library(library.Id), l => l is { Indexing: null, UnreadableCount: 1 }, "the file it isn't allowed to read");
		await StopAsync(first);
		File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite);

		var second = Start();

		await second.Indexed(library.Id, 1);
		Assert.Empty(await second.Unreadable(library.Id));
	}
}
