using Kura.Models;
using static Kura.Tests.Integration.Adding;

namespace Kura.Tests.Integration;

public sealed class AddedSetTests : LibraryFolderTest
{
	[Fact]
	public async Task A_batch_with_make_set_groups_its_added_files_in_natural_file_name_order_leaving_skipped_duplicates_out()
	{
		TestMedia.Image(LibraryFolder, "kept.png", 1);
		byte[] kept = await File.ReadAllBytesAsync(Path.Combine(LibraryFolder, "kept.png"));
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);

		var batch = await StartAsync(kura, library.Id, makeSet: true);
		var skipped = await AddAsync(kura, library.Id, batch.Id, "0.png", kept);
		await AddAsync(kura, library.Id, batch.Id, "10.png", Picked(ConfigFolder, 2));
		await AddAsync(kura, library.Id, batch.Id, "2.png", Picked(ConfigFolder, 3));
		await AddAsync(kura, library.Id, batch.Id, "1.png", Picked(ConfigFolder, 4));

		Assert.Equal(AddedOutcome.Already, skipped.Outcome);
		await kura.Indexed(library.Id, 4);
		var tiles = await kura.Images(library.Id);
		Assert.Equal(2, tiles.Count);
		var keptTile = tiles.Single(i => i.FileName == "kept.png");
		var setTile = tiles.Single(i => i.Set is not null);
		Assert.Null(keptTile.Set);
		Assert.Equal(3, setTile.Set!.Images.Count);
		Assert.Equal("1.png", setTile.FileName);
		var details = await kura.Details(library.Id, setTile.Id);
		Assert.Equal(["1.png", "2.png", "10.png"], details.Set!.Images.Select(i => i.FileName));
	}

	[Fact]
	public async Task A_batch_with_make_set_keeps_grouping_and_ordering_across_passes_and_restarts()
	{
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);

		var batch = await StartAsync(kura, library.Id, makeSet: true);
		await AddAsync(kura, library.Id, batch.Id, "10.png", Picked(ConfigFolder, 1));
		var first = (await kura.ImagesWhen(library.Id, images => images.Count == 1, "the first file indexed")).Single();
		Assert.Null(first.Set);

		await StopAsync(kura);
		kura = Start();
		await AddAsync(kura, library.Id, batch.Id, "2.png", Picked(ConfigFolder, 2));
		await SetMadeAsync(kura, library.Id, 2);

		await StopAsync(kura);
		string game = Path.Combine(ConfigFolder, "game-running");
		await File.WriteAllTextAsync(game, "");
		kura = Start($"test -e '{game}'");

		await AddAsync(kura, library.Id, batch.Id, "1.png", Picked(ConfigFolder, 3));
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Indexing?.Paused == true, "indexing to pause");
		await StopAsync(kura);
		File.Delete(game);
		kura = Start();

		await kura.Indexed(library.Id, 3);
		var tiles = await kura.Images(library.Id);
		var setTile = Assert.Single(tiles);
		Assert.Equal(3, setTile.Set!.Images.Count);
		Assert.Equal("1.png", setTile.FileName);
		var details = await kura.Details(library.Id, setTile.Id);
		Assert.Equal(["1.png", "2.png", "10.png"], details.Set!.Images.Select(i => i.FileName));
	}

	[Fact]
	public async Task A_batch_whose_set_ended_leaves_its_later_files_out_of_any_set()
	{
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);

		var batch = await StartAsync(kura, library.Id, makeSet: true);
		await AddAsync(kura, library.Id, batch.Id, "1.png", Picked(ConfigFolder, 1));
		await AddAsync(kura, library.Id, batch.Id, "2.png", Picked(ConfigFolder, 2));
		var set = await SetMadeAsync(kura, library.Id, 2);
		var removed = await kura.RemoveFromSet(library.Id, [set.Id]);
		Assert.Equal([set.Set!.Id], removed.EndedSets);

		await AddAsync(kura, library.Id, batch.Id, "3.png", Picked(ConfigFolder, 3));
		await AddAsync(kura, library.Id, batch.Id, "4.png", Picked(ConfigFolder, 4));
		await kura.Indexed(library.Id, 4);
		var tiles = await kura.Images(library.Id);
		Assert.Equal(4, tiles.Count);
		Assert.All(tiles, tile => Assert.Null(tile.Set));
	}

	[Fact]
	public async Task A_batch_with_fewer_than_two_readable_files_makes_no_set()
	{
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);

		var batch = await StartAsync(kura, library.Id, makeSet: true);
		await AddAsync(kura, library.Id, batch.Id, "1.png", Picked(ConfigFolder, 1));
		await AddAsync(kura, library.Id, batch.Id, "2.png", "not an image"u8.ToArray());

		await KuraApp.Eventually(() => BatchAsync(kura, library.Id, batch.Id), b => b.Waiting == 0, "both files processed");
		var images = await kura.ImagesWhen(library.Id, images => images.Count == 1, "the readable file indexed");
		var only = Assert.Single(images);
		Assert.Equal("1.png", only.FileName);
		Assert.Null(only.Set);
		Assert.Null((await kura.Details(library.Id, only.Id)).Set);
	}

	private static async Task<ImageResponse> SetMadeAsync(KuraApp kura, string libraryId, int images)
	{
		var tiles = await KuraApp.Eventually(() => kura.Images(libraryId), tiles => tiles is [{ Set: not null }], "the batch's set made");
		await kura.Indexed(libraryId, images);
		return tiles[0];
	}
}
