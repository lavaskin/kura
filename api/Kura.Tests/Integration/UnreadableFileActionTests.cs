using System.Net;
using System.Runtime.Versioning;
using Kura.Desktop;
using Kura.Indexing;

namespace Kura.Tests.Integration;

public sealed class UnreadableFileActionTests : LibraryFolderTest
{
	[Fact]
	public async Task Deleting_unreadable_files_when_it_cant_be_saved_puts_them_back()
	{
		string loose = TestMedia.Garbage(LibraryFolder, "loose.jpg");
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l is { Indexing: null, UnreadableCount: 1 }, "an unreadable file");
		var files = await kura.Unreadable(library.Id);
		RunSql("CREATE TRIGGER failing BEFORE DELETE ON file BEGIN SELECT RAISE(ABORT, 'failing on purpose'); END;");

		var failed = await kura.DeleteUnreadable(library.Id, [.. files.Select(f => f.Id)]);

		Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
		Assert.True(File.Exists(loose));
		Assert.Empty(Directory.GetFiles(Path.Combine(kura.TrashFolder, "files")));
	}

	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task Deleting_unreadable_files_moves_them_to_the_trash_and_forgets_them_but_keeps_one_kura_cant_move()
	{
		string loose = TestMedia.Garbage(LibraryFolder, "loose.jpg");
		string empty = Path.Combine(LibraryFolder, "empty.png");
		File.WriteAllBytes(empty, []);
		string stuck = TestMedia.Garbage(LibraryFolder, "locked/stuck.jpg");
		string fine = TestMedia.Image(LibraryFolder, "fine.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l is { Indexing: null, ImageCount: 1, UnreadableCount: 3 }, "one image and three unreadable files");
		var files = await kura.Unreadable(library.Id);
		var image = (await kura.Images(library.Id)).Single();
		int imageFile = (await kura.Details(library.Id, image.Id)).Files.Single().Id;
		string folder = Path.GetDirectoryName(stuck)!;
		File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
		try
		{
			var response = await kura.DeleteUnreadable(library.Id, [.. files.Select(f => f.Id), imageFile]);

			Assert.Contains("locked/stuck.jpg", await KuraApp.Refused(response, HttpStatusCode.Conflict));
			Assert.Equal(["locked/stuck.jpg"], (await kura.Unreadable(library.Id)).Select(f => f.Path));
			Assert.Equal((1, 0), KuraApp.UnreadableCounts(await kura.Library(library.Id)));
			Assert.True(File.Exists(stuck));
			Assert.False(File.Exists(loose) || File.Exists(empty));
			Assert.Equal(["empty.png", "loose.jpg"], Directory.GetFiles(Path.Combine(kura.TrashFolder, "files")).Select(Path.GetFileName).Order());
			Assert.True(File.Exists(fine));
			Assert.Equal([image.Id], (await kura.Images(library.Id)).Select(i => i.Id));
		}
		finally
		{
			File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		}
	}

	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task Try_again_reads_a_file_kura_wasnt_allowed_to_read_into_the_inbox_and_skips_a_cut_off_one()
	{
		string locked = TestMedia.Image(LibraryFolder, "locked.png", 1);
		File.SetUnixFileMode(locked, UnixFileMode.None);
		TestMedia.Truncated(LibraryFolder, "cut-off.png", 2);
		string waiting = Path.Combine(ConfigFolder, "wait");
		var clock = new TestClock(DateTimeOffset.UtcNow);
		var kura = Start($"test -e '{waiting}'", clock);
		var library = await kura.AddLibrary(LibraryFolder);
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l is { Indexing: null, UnreadableCount: 2 }, "two unreadable files");
		var files = await kura.Unreadable(library.Id);
		Assert.Equal([("cut-off.png", false), ("locked.png", true)], files.Select(f => (f.Path, f.Retryable)));
		File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite);
		File.WriteAllText(waiting, "");
		clock.Skip(PauseGate.DefaultCheckEvery);

		var response = await kura.RetryUnreadable(library.Id, [.. files.Select(f => f.Id)]);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		var paused = await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Indexing?.Paused == true, "Try again to wait for the pause command");
		Assert.Equal(1, paused.Indexing!.Found);
		File.Delete(waiting);
		var read = (await kura.ImagesWhen(library.Id, images => images.Count == 1, "the file kura is now allowed to read")).Single();
		Assert.Equal(("locked.png", false), (read.FileName, read.Archived));
		Assert.Equal(["cut-off.png"], (await kura.Unreadable(library.Id)).Select(f => f.Path));
	}

	[Fact]
	public async Task Show_in_folder_finds_an_unreadable_file_and_ids_that_arent_unreadable_files_are_skipped()
	{
		TestMedia.Garbage(LibraryFolder, "garbage.jpg");
		TestMedia.Image(LibraryFolder, "fine.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l is { Indexing: null, ImageCount: 1, UnreadableCount: 1 }, "one image and one unreadable file");
		int garbage = (await kura.Unreadable(library.Id)).Single().Id;
		var image = (await kura.Images(library.Id)).Single();
		int imageFile = (await kura.Details(library.Id, image.Id)).Files.Single().Id;

		var showing = await kura.Client.PostAsync($"/api/libraries/{library.Id}/files/{garbage}/show-in-folder", null);

		Assert.EndsWith(DesktopSession.NoSession, await KuraApp.Refused(showing, HttpStatusCode.BadGateway));
		Assert.Equal(HttpStatusCode.NoContent, (await kura.IgnoreUnreadable(library.Id, [imageFile, 999])).StatusCode);
		Assert.Equal((1, 0), KuraApp.UnreadableCounts(await kura.Library(library.Id)));
		Assert.Equal(HttpStatusCode.Accepted, (await kura.RetryUnreadable(library.Id, [imageFile])).StatusCode);
		await KuraApp.Refused(await kura.IgnoreUnreadable(library.Id, []), HttpStatusCode.BadRequest);
		await KuraApp.Refused(await kura.DeleteUnreadable(library.Id, null), HttpStatusCode.BadRequest);
		await KuraApp.Refused(await kura.RetryUnreadable(library.Id, []), HttpStatusCode.BadRequest);
		Assert.Equal(["garbage.jpg"], (await kura.Unreadable(library.Id)).Select(f => f.Path));
	}
}
