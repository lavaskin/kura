using System.Net;
using System.Runtime.Versioning;

namespace Kura.Tests.Integration;

public sealed class UnreadableFileTests : LibraryFolderTest
{
	[Fact]
	public async Task A_file_kura_cant_read_is_listed_with_the_reason_and_indexing_carries_on()
	{
		TestMedia.Image(LibraryFolder, "fine.png", 1);
		string cutOff = TestMedia.Truncated(LibraryFolder, "cut-off.png", 2);
		string garbage = TestMedia.Garbage(LibraryFolder, "garbage.jpg");
		string empty = Path.Combine(LibraryFolder, "empty.webp");
		File.WriteAllBytes(empty, []);
		var kura = Start();

		var library = await kura.AddLibrary(LibraryFolder);
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l is { Indexing: null, ImageCount: 1, UnreadableCount: 3 }, "one image and three unreadable files");

		var unreadable = await kura.Unreadable(library.Id);
		Assert.Equal(
			[
				("cut-off.png", new FileInfo(cutOff).Length, File.GetLastWriteTimeUtc(cutOff)),
				("empty.webp", 0L, File.GetLastWriteTimeUtc(empty)),
				("garbage.jpg", new FileInfo(garbage).Length, File.GetLastWriteTimeUtc(garbage)),
			],
			unreadable.Select(f => (f.Path, f.Size, f.Modified)));
		Assert.All(unreadable, file => Assert.False(string.IsNullOrWhiteSpace(file.Reason)));
		Assert.All(unreadable, file => Assert.False(file.Ignored || file.Retryable));
		Assert.Equal(3, unreadable.Select(f => f.Id).Distinct().Count());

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

	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task An_ignored_file_stays_ignored_when_read_again_unchanged_after_a_restart_until_it_changes_and_is_still_unreadable()
	{
		string ignored = TestMedia.Image(LibraryFolder, "a.png", 1);
		File.SetUnixFileMode(ignored, UnixFileMode.None);
		TestMedia.Garbage(LibraryFolder, "b.jpg");
		var first = Start();
		var library = await first.AddLibrary(LibraryFolder);
		await KuraApp.Eventually(() => first.Library(library.Id), l => l is { Indexing: null, UnreadableCount: 2 }, "two unreadable files");
		int a = (await first.Unreadable(library.Id)).Single(f => f.Path == "a.png").Id;

		Assert.Equal(HttpStatusCode.NoContent, (await first.IgnoreUnreadable(library.Id, [a])).StatusCode);

		Assert.Equal((1, 1), KuraApp.UnreadableCounts(await first.Library(library.Id)));
		Assert.Equal([("b.jpg", false), ("a.png", true)], (await first.Unreadable(library.Id)).Select(f => (f.Path, f.Ignored)));
		Assert.Equal(HttpStatusCode.NoContent, (await first.IgnoreUnreadable(library.Id, [a], ignored: false)).StatusCode);
		Assert.Equal((2, 0), KuraApp.UnreadableCounts(await first.Library(library.Id)));
		await first.IgnoreUnreadable(library.Id, [a]);
		await StopAsync(first);

		var second = Start();

		var readAgain = await KuraApp.Eventually(() => second.Library(library.Id), l => l is { Indexing: null, IndexedAt: not null }, "the file it isn't allowed to read read again");
		Assert.Equal((1, 1), KuraApp.UnreadableCounts(readAgain));
		Assert.Equal([("b.jpg", false), ("a.png", true)], (await second.Unreadable(library.Id)).Select(f => (f.Path, f.Ignored)));
		File.SetUnixFileMode(ignored, UnixFileMode.UserWrite);
		File.AppendAllText(ignored, "changed");
		File.SetUnixFileMode(ignored, UnixFileMode.None);
		await KuraApp.Eventually(() => second.Library(library.Id), l => l.Indexing is null && KuraApp.UnreadableCounts(l) == (2, 0), "the changed file counted again");
		Assert.Equal([("a.png", false), ("b.jpg", false)], (await second.Unreadable(library.Id)).Select(f => (f.Path, f.Ignored)));
	}
}
