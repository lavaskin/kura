using System.Net;
using Kura.Models;
using static Kura.Tests.Integration.Adding;

namespace Kura.Tests.Integration;

public sealed class AddedSourceTests : LibraryFolderTest
{
	[Fact]
	public async Task A_source_sent_with_a_file_waits_through_a_restart_and_the_first_one_sent_is_its_images()
	{
		string game = Path.Combine(ConfigFolder, "game-running");
		await File.WriteAllTextAsync(game, "");
		var kura = Start($"test -e '{game}'");
		string library = (await kura.AddLibrary(LibraryFolder)).Id;
		var batch = await StartAsync(kura, library);
		byte[] miku = Picked(ConfigFolder, 1);
		byte[] rin = Picked(ConfigFolder, 2);

		await AddAsync(kura, library, batch.Id, "miku.png", miku, "https://example.com/post?id=1&page=2");
		await AddAsync(kura, library, batch.Id, "rin.png", rin);
		var second = await AddAsync(kura, library, batch.Id, "miku.png", miku, "https://example.com/later");
		var late = await AddAsync(kura, library, batch.Id, "rin.png", rin, "https://example.com/rin");
		await StopAsync(kura);
		File.Delete(game);
		var again = Start();

		Assert.Equal((AddedOutcome.Waiting, AddedOutcome.Waiting), (second.Outcome, late.Outcome));
		var images = (await again.ImagesWhen(library, images => images.Count == 2, "both indexed")).ToDictionary(i => i.FileName, i => i.Id);
		Assert.Equal("https://example.com/post?id=1&page=2", (await again.Details(library, images["miku.png"])).Source);
		Assert.Equal("https://example.com/rin", (await again.Details(library, images["rin.png"])).Source);
	}

	[Fact]
	public async Task A_file_renamed_before_its_read_and_sent_again_keeps_the_first_source_sent()
	{
		string game = Path.Combine(ConfigFolder, "game-running");
		await File.WriteAllTextAsync(game, "");
		var kura = Start($"test -e '{game}'");
		string library = (await kura.AddLibrary(LibraryFolder)).Id;
		var batch = await StartAsync(kura, library);
		byte[] miku = Picked(ConfigFolder, 1);

		await AddAsync(kura, library, batch.Id, "miku.png", miku, "https://example.com/first");
		File.Move(Path.Combine(LibraryFolder, "miku.png"), Path.Combine(LibraryFolder, "renamed.png"));
		var again = await AddAsync(kura, library, batch.Id, "miku.png", miku, "https://example.com/second");
		await StopAsync(kura);
		File.Delete(game);
		var restarted = Start();

		Assert.Equal(AddedOutcome.Added, again.Outcome);
		var image = Assert.Single(await restarted.ImagesWhen(library, images => images.Count == 1, "indexed"));
		Assert.Equal("https://example.com/first", (await restarted.Details(library, image.Id)).Source);
	}

	[Fact]
	public async Task A_file_already_in_the_library_gets_the_source_sent_only_when_it_has_none()
	{
		string path = TestMedia.Image(LibraryFolder, "kept.png", 1);
		byte[] kept = await File.ReadAllBytesAsync(path);
		var kura = Start();
		string library = (await kura.AddLibrary(LibraryFolder)).Id;
		await kura.Indexed(library, 1);
		var batch = await StartAsync(kura, library);

		var first = await AddAsync(kura, library, batch.Id, "copy.png", kept, "https://example.com/1");
		await AddAsync(kura, library, batch.Id, "copy.png", kept, "https://example.com/2");

		Assert.Equal(AddedOutcome.Already, first.Outcome);
		Assert.Equal("https://example.com/1", (await kura.Details(library, first.ImageId!.Value)).Source);
	}

	[Fact]
	public async Task A_file_sent_with_a_source_that_isnt_a_web_address_is_refused_and_not_written()
	{
		var kura = Start();
		string library = (await kura.AddLibrary(LibraryFolder)).Id;
		var batch = await StartAsync(kura, library);

		await KuraApp.Refused(
			await PostFile(kura, library, batch.Id, "miku.png", Picked(ConfigFolder, 1), source: "javascript:alert(1)"),
			HttpStatusCode.BadRequest);

		Assert.False(File.Exists(Path.Combine(LibraryFolder, "miku.png")));
	}
}
