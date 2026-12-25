using System.Net;
using System.Net.Http.Json;
using Kura.Libraries;
using Kura.Models;
using static Kura.Tests.Integration.Adding;

namespace Kura.Tests.Integration;

public sealed class AddingFilesTests : LibraryFolderTest
{
	private const string Batch = "_tosort/2026-12-21 22.40";

	[Fact]
	public async Task Files_go_into_a_batch_folder_in_the_inbox_folder_keeping_their_names_with_a_number_when_one_is_taken()
	{
		TestMedia.Image(LibraryFolder, "_tosort/waiting.png", 1);
		TestMedia.Image(LibraryFolder, "blue archive/_tosort/elf.png", 2);
		var kura = Start(time: new TestClock(StartedAt));
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 2);
		await kura.Import(library.Id, new ImportRequest(null, null, [Inbox], null, false));

		var batch = await StartAsync(kura, library.Id);
		var next = await StartAsync(kura, library.Id);
		var added = new[]
		{
			await AddAsync(kura, library.Id, batch.Id, "miku.png", Picked(ConfigFolder, 3)),
			await AddAsync(kura, library.Id, batch.Id, "miku.png", Picked(ConfigFolder, 4)),
			await AddAsync(kura, library.Id, batch.Id, ".miku.png", Picked(ConfigFolder, 5)),
		};

		Assert.Equal((Batch, $"{Batch} (1)", 0), (batch.Folder, next.Folder, batch.Waiting));
		Assert.Equal(
			[$"{Batch}/miku.png", $"{Batch}/miku (1).png", $"{Batch}/_.miku.png"],
			added.Select(file => file.Path));
		Assert.All(added, file => Assert.Equal((AddedOutcome.Added, null), (file.Outcome, file.ImageId)));
		Assert.False(Directory.Exists(Path.Combine(LibraryFolder, next.Folder)));
		Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(LibraryFolder, Library.KuraFolderName, "adding")));

		var images = await kura.ImagesWhen(library.Id, images => images.Count == 5, "the added files indexed");
		var batched = await kura.Images(library.Id, $"&q={Uri.EscapeDataString($"folder:\"{Batch}\" inbox")}");
		Assert.Equal(["_.miku.png", "miku (1).png", "miku.png"], batched.Select(i => i.FileName).Order(StringComparer.Ordinal));
		Assert.All(images, image => Assert.False(image.Archived));
	}

	[Fact]
	public async Task A_library_with_no_inbox_folder_gets_them_loose_in_its_own_folder_and_a_type_kura_doesnt_read_is_refused()
	{
		TestMedia.Image(LibraryFolder, "genshin/hutao.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);

		string badTag = await KuraApp.Refused(await PostStart(kura, library.Id, ["inbox"]), HttpStatusCode.BadRequest);
		var batch = await StartAsync(kura, library.Id, ["character:hu_tao"]);
		var added = await AddAsync(kura, library.Id, batch.Id, "new.png", Picked(ConfigFolder, 2));
		string refused = await KuraApp.Refused(
			await PostFile(kura, library.Id, batch.Id, "notes.txt", "from the artist's page"u8.ToArray()),
			HttpStatusCode.UnsupportedMediaType);

		Assert.Equal("Couldn't add the files: a tag's name can't be inbox, which searches use.", badTag);
		Assert.Equal("", batch.Folder);
		Assert.Equal(new AddedFileResponse(AddedOutcome.Added, "new.png", null), added);
		Assert.Equal("Couldn't add notes.txt: kura reads pictures and animations in PNG, JPEG, WebP, GIF, AVIF and BMP, and videos in MP4, WebM, MOV and MKV.", refused);
		Assert.False(File.Exists(Path.Combine(LibraryFolder, "notes.txt")));
		Assert.Equal(["genshin"], Directory.GetDirectories(LibraryFolder).Select(Path.GetFileName).Where(name => name != Library.KuraFolderName));
		var image = (await kura.ImagesWhen(library.Id, images => images.Count == 2, "the added file indexed")).Single(i => i.FileName == "new.png");
		Assert.Equal(["hu_tao"], (await kura.Details(library.Id, image.Id)).Tags.Select(t => t.Name));
	}

	[Fact]
	public async Task A_file_sent_as_a_type_another_site_could_send_without_asking_is_refused()
	{
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		var batch = await StartAsync(kura, library.Id);
		byte[] picked = Picked(ConfigFolder, 1);

		foreach (string? contentType in new[] { null, "text/plain", "multipart/form-data", "application/x-www-form-urlencoded" })
		{
			string refused = await KuraApp.Refused(
				await PostFile(kura, library.Id, batch.Id, "sneaky.png", picked, contentType),
				HttpStatusCode.UnsupportedMediaType);
			Assert.Equal("Couldn't add sneaky.png: kura only takes a file sent as application/octet-stream.", refused);
		}

		Assert.False(File.Exists(Path.Combine(LibraryFolder, "sneaky.png")));
	}

	[Fact]
	public async Task A_file_added_but_deleted_before_kura_read_it_isnt_waiting_any_more_and_its_contents_can_be_added_again()
	{
		string game = Path.Combine(ConfigFolder, "game-running");
		await File.WriteAllTextAsync(game, "");
		var kura = Start($"test -e '{game}'");
		var library = await kura.AddLibrary(LibraryFolder);
		var batch = await StartAsync(kura, library.Id);
		byte[] miku = Picked(ConfigFolder, 1);

		var first = await AddAsync(kura, library.Id, batch.Id, "miku.png", miku);
		var waiting = await BatchAsync(kura, library.Id, batch.Id);
		File.Delete(Path.Combine(LibraryFolder, first.Path));
		var gone = await BatchAsync(kura, library.Id, batch.Id);
		var again = await AddAsync(kura, library.Id, batch.Id, "miku.png", miku);

		Assert.Equal((1, 0), (waiting.Waiting, gone.Waiting));
		Assert.Equal(new AddedFileResponse(AddedOutcome.Added, "miku.png", null), again);
		Assert.Equal(1, (await BatchAsync(kura, library.Id, batch.Id)).Waiting);
	}

	[Fact]
	public async Task A_file_that_cant_be_placed_is_refused_and_leaves_nothing_half_added()
	{
		TestMedia.Image(LibraryFolder, "_tosort/waiting.png", 1);
		var kura = Start(time: new TestClock(StartedAt));
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		await kura.Import(library.Id, new ImportRequest(null, null, null, [InboxFolder], false));
		var batch = await StartAsync(kura, library.Id);
		Assert.Equal(Batch, batch.Folder);
		await File.WriteAllTextAsync(Path.Combine(LibraryFolder, batch.Folder), "in the way");

		string refused = await KuraApp.Refused(
			await PostFile(kura, library.Id, batch.Id, "miku.png", Picked(ConfigFolder, 2)),
			HttpStatusCode.Conflict);

		Assert.Equal("Couldn't add miku.png: there's a file or a link where its folder would be.", refused);
		Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(LibraryFolder, Library.KuraFolderName, "adding")));
	}

	[Fact]
	public async Task A_file_already_in_the_library_isnt_written_again_and_one_deleted_before_is_written_and_marked()
	{
		TestMedia.Image(LibraryFolder, "kept.png", 1);
		TestMedia.Image(LibraryFolder, "gone.png", 2);
		byte[] kept = await File.ReadAllBytesAsync(Path.Combine(LibraryFolder, "kept.png"));
		byte[] gone = await File.ReadAllBytesAsync(Path.Combine(LibraryFolder, "gone.png"));
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		var images = (await kura.ImagesWhen(library.Id, images => images.Count == 2, "both indexed")).ToDictionary(i => i.FileName, i => i.Id);
		var deleted = await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/images/delete", new DeleteImagesRequest([images["gone.png"]]), KuraApp.Json);
		Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);

		var batch = await StartAsync(kura, library.Id);
		var again = await AddAsync(kura, library.Id, batch.Id, "copy.png", kept);
		var back = await AddAsync(kura, library.Id, batch.Id, "gone.png", gone);

		Assert.Equal(new AddedFileResponse(AddedOutcome.Already, "kept.png", images["kept.png"]), again);
		Assert.Equal(new AddedFileResponse(AddedOutcome.DeletedBefore, "gone.png", null), back);
		Assert.False(File.Exists(Path.Combine(LibraryFolder, "copy.png")));
		var after = await kura.ImagesWhen(library.Id, images => images.Count == 2 && images.Any(i => i.FileName == "gone.png"), "the file deleted before indexed");
		Assert.True(after.Single(i => i.FileName == "gone.png").DeletedBefore);
	}

	[Fact]
	public async Task Adding_a_file_whose_only_indexed_copy_was_removed_from_disk_before_indexing_noticed_adds_it_regression_it_answered_already()
	{
		string game = Path.Combine(ConfigFolder, "game-running");
		string original = TestMedia.Image(LibraryFolder, "kept.png", 1);
		byte[] bytes = await File.ReadAllBytesAsync(original);
		var kura = Start($"test -e '{game}'");
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);

		await File.WriteAllTextAsync(game, "");
		File.Delete(original);

		var batch = await StartAsync(kura, library.Id);
		var added = await AddAsync(kura, library.Id, batch.Id, "readded.png", bytes);

		Assert.Equal(new AddedFileResponse(AddedOutcome.Added, "readded.png", null), added);
		Assert.True(File.Exists(Path.Combine(LibraryFolder, added.Path)));
	}
}
