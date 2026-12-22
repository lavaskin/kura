using System.Net;
using Kura.Data;
using Kura.Models;
using static Kura.Tests.Integration.Adding;

namespace Kura.Tests.Integration;

public sealed class AddedFileChoicesTests : LibraryFolderTest
{
	[Fact]
	public async Task A_batchs_tags_and_archive_are_given_as_each_file_is_indexed_and_keep_sorted_moves_the_archived_ones_into_their_places()
	{
		TestMedia.Image(LibraryFolder, "genshin/hutao/a.png", 1);
		TestMedia.Image(LibraryFolder, "genshin/hutao/b.png", 2);
		TestMedia.Image(LibraryFolder, "_tosort/waiting.png", 3);
		var kura = Start(time: new TestClock(StartedAt));
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 3);
		await kura.Import(library.Id, new ImportRequest(null, null, null, [InboxFolder], false));
		Assert.Equal(HttpStatusCode.Accepted, (await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy", null)).StatusCode);
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Tidying is null && l.KeepSorted, "the library tidied");

		var sorted = await StartAsync(kura, library.Id, ["series:genshin", "character:hutao"], archive: true);
		var waiting = await StartAsync(kura, library.Id, ["character:hutao"]);
		await AddAsync(kura, library.Id, sorted.Id, "c.png", Picked(ConfigFolder, 4));
		await AddAsync(kura, library.Id, sorted.Id, "d.png", Picked(ConfigFolder, 5));
		await AddAsync(kura, library.Id, waiting.Id, "e.png", Picked(ConfigFolder, 6));

		await KuraApp.Eventually(
			() => Task.FromResult(
				new[] { "c.png", "d.png" }.All(name => File.Exists(Path.Combine(LibraryFolder, "genshin/hutao", name)))
				&& !Directory.Exists(Path.Combine(LibraryFolder, sorted.Folder))),
			moved => moved,
			"the archived files moved into their place");
		var images = (await kura.ImagesWhen(library.Id, images => images.Count == 6, "the added files indexed")).ToDictionary(i => i.FileName);
		Assert.Equal((true, true, false), (images["c.png"].Archived, images["d.png"].Archived, images["e.png"].Archived));
		Assert.True(File.Exists(Path.Combine(LibraryFolder, waiting.Folder, "e.png")));
		Assert.Equal(
			[("genshin", TagSource.Hand), ("hutao", TagSource.Hand)],
			await GivenAsync(kura, library.Id, images["c.png"].Id));
		Assert.Equal([("hutao", TagSource.Hand)], await GivenAsync(kura, library.Id, images["e.png"].Id));
	}

	[Fact]
	public async Task A_batchs_choices_are_kept_across_a_restart_while_the_pause_command_holds_the_indexer()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		await StopAsync(kura);
		string game = Path.Combine(ConfigFolder, "game-running");
		await File.WriteAllTextAsync(game, "");
		kura = Start($"test -e '{game}'");

		var batch = await StartAsync(kura, library.Id, ["character:hatsune_miku"], archive: true);
		byte[] miku = Picked(ConfigFolder, 2);
		var added = await AddAsync(kura, library.Id, batch.Id, "miku.png", miku);
		var again = await AddAsync(kura, library.Id, batch.Id, "miku again.png", miku);
		var paused = await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Indexing?.Paused == true, "indexing to pause");
		var waiting = await BatchAsync(kura, library.Id, batch.Id);
		await StopAsync(kura);
		File.Delete(game);
		kura = Start();

		Assert.Equal(new AddedFileResponse(AddedOutcome.Added, "miku.png", null), added);
		Assert.Equal(new AddedFileResponse(AddedOutcome.Waiting, "miku.png", null), again);
		Assert.Equal(1, paused.ImageCount);
		Assert.Equal(new AdditionResponse(batch.Id, "", 1), waiting);
		var image = (await kura.ImagesWhen(library.Id, images => images.Count == 2, "the added file indexed")).Single(i => i.FileName == "miku.png");
		Assert.True(image.Archived);
		Assert.Equal([("hatsune_miku", TagSource.Hand)], await GivenAsync(kura, library.Id, image.Id));
		Assert.Equal(0, (await BatchAsync(kura, library.Id, batch.Id)).Waiting);
	}

	private static async Task<List<(string Name, TagSource? Source)>> GivenAsync(KuraApp kura, string libraryId, int imageId) =>
		[.. (await kura.Details(libraryId, imageId)).Tags.Select(t => (t.Name, t.Source)).OrderBy(t => t.Name, StringComparer.Ordinal)];
}
