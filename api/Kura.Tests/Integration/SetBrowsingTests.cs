using System.Net;
using System.Net.Http.Json;
using Kura.Data;
using Kura.Models;

namespace Kura.Tests.Integration;

public sealed class SetBrowsingTests : LibraryFolderTest
{
	[Fact]
	public async Task The_grid_folds_sets_pages_every_sort_without_repeats_or_skips_and_filters_fold_only_matching_images()
	{
		var made = new[]
		{
			TestMedia.Image(LibraryFolder, "s1_1.png", 1, 300, 300),
			TestMedia.Image(LibraryFolder, "s1_2.png", 2, 120, 120),
			TestMedia.Image(LibraryFolder, "s1_3.png", 3, 250, 250),
			TestMedia.Image(LibraryFolder, "s2_1.png", 4, 200, 200),
			TestMedia.Image(LibraryFolder, "s2_2.png", 5, 400, 400),
			TestMedia.Image(LibraryFolder, "solo_a.png", 6, 350, 350),
			TestMedia.Image(LibraryFolder, "solo_b.png", 7, 150, 150),
		};
		var start = new DateTime(2025, 1, 1, 12, 0, 0, DateTimeKind.Utc);
		foreach (var (file, i) in made.Select((file, i) => (file, i)))
		{
			File.SetLastWriteTimeUtc(file, start.AddDays(i * 3 % made.Length).AddTicks(i));
		}

		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, made.Length);
		var byName = (await kura.Images(library.Id)).ToDictionary(i => i.FileName, i => i.Id);

		var set1 = await kura.MakeSet(library.Id, [byName["s1_1.png"], byName["s1_2.png"], byName["s1_3.png"]]);
		var set2 = await kura.MakeSet(library.Id, [byName["s2_1.png"], byName["s2_2.png"]]);
		await kura.Tag(library.Id, byName["s1_2.png"], "bikini");
		await kura.Tag(library.Id, byName["s1_3.png"], "bikini");
		await kura.Tag(library.Id, byName["s2_2.png"], "bikini");
		await kura.Tag(library.Id, byName["solo_a.png"], "portrait");

		var expectedTiles = new[] { byName["s1_1.png"], byName["s2_1.png"], byName["solo_a.png"], byName["solo_b.png"] };
		foreach (string sort in new[] { "newest", "oldest", "modified", "size", "resolution", "random&seed=7", "tagcount" })
		{
			var paged = await kura.Images(library.Id, $"&sort={sort}");
			Assert.Equal(expectedTiles.Length, paged.Count);
			Assert.Equal(expectedTiles.Order(), paged.Select(i => i.Id).Order());
			var s1Tile = paged.Single(i => i.Id == byName["s1_1.png"]);
			Assert.Equal(set1.Id, s1Tile.Set?.Id);
			Assert.Equal([byName["s1_1.png"], byName["s1_2.png"], byName["s1_3.png"]], s1Tile.Set?.Images.Select(i => i.Id));
			var s2Tile = paged.Single(i => i.Id == byName["s2_1.png"]);
			Assert.Equal(set2.Id, s2Tile.Set?.Id);
			Assert.Equal([byName["s2_1.png"], byName["s2_2.png"]], s2Tile.Set?.Images.Select(i => i.Id));
			Assert.Null(paged.Single(i => i.Id == byName["solo_a.png"]).Set);
		}

		var bikini = await kura.Images(library.Id, "&q=bikini");
		Assert.Equal(2, bikini.Count);
		var bikini1 = bikini.Single(i => i.Id == byName["s1_2.png"]);
		Assert.Equal(set1.Id, bikini1.Set?.Id);
		Assert.Equal([byName["s1_2.png"], byName["s1_3.png"]], bikini1.Set?.Images.Select(i => i.Id));
		Assert.Equal(["s1_2.png", "s1_3.png"], bikini1.Set?.Images.Select(i => i.FileName));
		var member = (await kura.Details(library.Id, byName["s1_3.png"])).Image;
		Assert.Equal(member.Sha256, bikini1.Set?.Images[1].Sha256);
		var bikini2 = bikini.Single(i => i.Id == byName["s2_2.png"]);
		Assert.Equal(set2.Id, bikini2.Set?.Id);
		Assert.Equal([byName["s2_2.png"]], bikini2.Set?.Images.Select(i => i.Id));
	}

	[Fact]
	public async Task Details_returns_every_image_of_a_set_under_safe_mode_and_previous_and_next_around_the_sets_tile()
	{
		TestMedia.Image(LibraryFolder, "top.png", 1, 400, 400);
		TestMedia.Image(LibraryFolder, "set_1.png", 2, 300, 300);
		TestMedia.Image(LibraryFolder, "set_2.png", 3, 100, 100);
		TestMedia.Image(LibraryFolder, "set_3.png", 4, 250, 250);
		TestMedia.Image(LibraryFolder, "bottom.png", 5, 200, 200);

		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 5);
		var byName = (await kura.Images(library.Id)).ToDictionary(i => i.FileName, i => i.Id);
		var set = await kura.MakeSet(library.Id, [byName["set_1.png"], byName["set_2.png"], byName["set_3.png"]]);
		Assert.Equal(
			HttpStatusCode.OK,
			(await kura.ChangeImages(library.Id, new ChangeImagesRequest([byName["set_2.png"]], Archived: null, Rating: Rating.Explicit))).StatusCode);
		Assert.Equal(
			HttpStatusCode.OK,
			(await kura.ChangeImages(library.Id, new ChangeImagesRequest([byName["set_1.png"], byName["set_3.png"]], Archived: null, Rating: Rating.General))).StatusCode);

		var fromBase = await kura.Details(library.Id, byName["set_1.png"], "sort=resolution");
		Assert.Equal(set.Id, fromBase.Set?.Id);
		Assert.Equal([byName["set_1.png"], byName["set_2.png"], byName["set_3.png"]], fromBase.Set?.Images.Select(i => i.Id));
		Assert.Equal((byName["top.png"], byName["bottom.png"]), (fromBase.Previous?.Id, fromBase.Next?.Id));

		var fromVariant = await kura.Details(library.Id, byName["set_3.png"], "sort=resolution");
		Assert.Equal((byName["top.png"], byName["bottom.png"]), (fromVariant.Previous?.Id, fromVariant.Next?.Id));

		var safe = await kura.Details(library.Id, byName["set_1.png"], "sort=resolution&safe=true");
		Assert.Equal([byName["set_1.png"], byName["set_2.png"], byName["set_3.png"]], safe.Set?.Images.Select(i => i.Id));
		Assert.Equal(Rating.Explicit, safe.Set?.Images[1].Rating);

		var safeGrid = await kura.Images(library.Id, "&sort=resolution&safe=true");
		var safeTile = safeGrid.Single(i => i.Id == byName["set_1.png"]);
		Assert.Equal([byName["set_1.png"], byName["set_3.png"]], safeTile.Set?.Images.Select(i => i.Id));
	}

	[Fact]
	public async Task A_tile_under_safe_mode_lists_the_images_of_its_set_matching_the_search_that_safe_mode_hides_so_its_badge_counts_them()
	{
		TestMedia.Image(LibraryFolder, "1.png", 1, 300, 300);
		TestMedia.Image(LibraryFolder, "2.png", 2, 200, 200);
		TestMedia.Image(LibraryFolder, "3.png", 3, 100, 100);
		TestMedia.Image(LibraryFolder, "4.png", 4, 50, 50);

		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 4);
		var byName = (await kura.Images(library.Id)).ToDictionary(i => i.FileName, i => i.Id);
		await kura.MakeSet(library.Id, [byName["1.png"], byName["2.png"], byName["3.png"], byName["4.png"]]);
		foreach (string name in new[] { "2.png", "3.png", "4.png" })
		{
			await kura.Tag(library.Id, byName[name], "bikini");
		}
		Assert.Equal(
			HttpStatusCode.OK,
			(await kura.ChangeImages(library.Id, new ChangeImagesRequest([byName["1.png"], byName["3.png"]], Archived: null, Rating: Rating.Explicit))).StatusCode);
		Assert.Equal(
			HttpStatusCode.OK,
			(await kura.ChangeImages(library.Id, new ChangeImagesRequest([byName["2.png"], byName["4.png"]], Archived: null, Rating: Rating.General))).StatusCode);

		var plain = (await kura.Images(library.Id, "&q=bikini")).Single();
		Assert.Equal([byName["2.png"], byName["3.png"], byName["4.png"]], plain.Set?.Images.Select(i => i.Id));
		Assert.Empty(plain.Set!.HiddenIds);

		var safe = (await kura.Images(library.Id, "&q=bikini&safe=true")).Single();
		Assert.Equal([byName["2.png"], byName["4.png"]], safe.Set?.Images.Select(i => i.Id));
		Assert.Equal([byName["3.png"]], safe.Set?.HiddenIds);
	}

	[Fact]
	public async Task Searching_by_set_finds_images_in_or_out_of_sets_and_reserves_the_set_prefix()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		TestMedia.Image(LibraryFolder, "b.png", 2);
		TestMedia.Image(LibraryFolder, "c.png", 3);

		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 3);
		var byName = (await kura.Images(library.Id)).ToDictionary(i => i.FileName, i => i.Id);
		await kura.MakeSet(library.Id, [byName["a.png"], byName["b.png"]]);

		var inSets = await kura.Images(library.Id, "&q=set:any");
		Assert.Equal([byName["a.png"]], inSets.Select(i => i.Id));
		Assert.Equal([byName["a.png"], byName["b.png"]], inSets[0].Set?.Images.Select(i => i.Id));

		var outOfSets = await kura.Images(library.Id, "&q=set:none");
		Assert.Equal([byName["c.png"]], outOfSets.Select(i => i.Id));

		var excluded = await kura.Images(library.Id, "&q=-set:any");
		Assert.Equal([byName["c.png"]], excluded.Select(i => i.Id));

		var badTag = await kura.AddTag(library.Id, byName["c.png"], "set:mine");
		await KuraApp.Refused(badTag, HttpStatusCode.BadRequest);

		var tag = await kura.Tag(library.Id, byName["c.png"], "solo");
		var badAlias = await kura.Client.PostAsJsonAsync(
			$"/api/libraries/{library.Id}/tags/{tag.TagId}/aliases",
			new AddAliasRequest("set:other"),
			KuraApp.Json);
		await KuraApp.Refused(badAlias, HttpStatusCode.BadRequest);

		var badCategory = await kura.Client.PostAsJsonAsync(
			$"/api/libraries/{library.Id}/categories",
			new AddCategoryRequest("set", CategoryColour.Blue),
			KuraApp.Json);
		await KuraApp.Refused(badCategory, HttpStatusCode.BadRequest);

		var categories = await kura.CategoryIds(library.Id);
		var badPrefix = await kura.Client.PostAsJsonAsync(
			$"/api/libraries/{library.Id}/categories/{categories["general"]}/prefixes",
			new AddPrefixRequest("set"),
			KuraApp.Json);
		await KuraApp.Refused(badPrefix, HttpStatusCode.BadRequest);
	}

	[Fact]
	public async Task Unfolded_listing_places_each_sets_images_together_where_its_tile_sorts_with_neighbours_and_paging()
	{
		TestMedia.Image(LibraryFolder, "top.png", 1, 400, 400);
		TestMedia.Image(LibraryFolder, "s1.png", 2, 300, 300);
		TestMedia.Image(LibraryFolder, "s2.png", 3, 50, 50);
		TestMedia.Image(LibraryFolder, "s3.png", 4, 500, 500);
		TestMedia.Image(LibraryFolder, "bottom.png", 5, 200, 200);

		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 5);
		var byName = (await kura.Images(library.Id)).ToDictionary(i => i.FileName, i => i.Id);
		await kura.MakeSet(library.Id, [byName["s1.png"], byName["s2.png"], byName["s3.png"]]);

		var byResolution = await kura.Images(library.Id, "&sort=resolution&fold=false");
		Assert.Equal(
			["top.png", "s1.png", "s2.png", "s3.png", "bottom.png"],
			byResolution.Select(i => i.FileName));
		Assert.All(byResolution, i => Assert.Null(i.Set));

		for (int i = 0; i < byResolution.Count; i++)
		{
			var details = await kura.Details(library.Id, byResolution[i].Id, "sort=resolution&fold=false&remaining=true");
			Assert.Equal(i > 0 ? byResolution[i - 1].Id : (int?)null, details.Previous?.Id);
			Assert.Equal(i + 1 < byResolution.Count ? byResolution[i + 1].Id : (int?)null, details.Next?.Id);
			Assert.Equal(byResolution.Count - i, details.Remaining);
		}

		foreach (string sort in new[] { "newest", "oldest", "modified", "size", "resolution", "random&seed=9", "tagcount" })
		{
			var paged = await kura.Images(library.Id, $"&sort={sort}&fold=false");
			Assert.Equal(5, paged.Count);
			Assert.Equal(byName.Values.Order(), paged.Select(i => i.Id).Order());
			int firstInSet = paged.FindIndex(i => i.FileName == "s1.png");
			Assert.Equal(["s1.png", "s2.png", "s3.png"], paged.Skip(firstInSet).Take(3).Select(i => i.FileName));
		}
	}

	[Fact]
	public async Task Filters_fold_only_the_images_that_match_so_the_inbox_shows_one_tile_for_new_variants_of_an_archived_base()
	{
		TestMedia.Image(LibraryFolder, "1.png", 1);
		TestMedia.Image(LibraryFolder, "2.png", 2);
		TestMedia.Image(LibraryFolder, "3.png", 3);
		TestMedia.Image(LibraryFolder, "4.png", 4);

		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 4);
		var byName = (await kura.Images(library.Id)).ToDictionary(i => i.FileName, i => i.Id);
		var set = await kura.MakeSet(library.Id, [byName["1.png"], byName["2.png"], byName["3.png"], byName["4.png"]]);
		Assert.Equal(
			HttpStatusCode.OK,
			(await kura.ChangeImages(library.Id, new ChangeImagesRequest([byName["1.png"]], Archived: true, Rating: null))).StatusCode);

		var inbox = Assert.Single(await kura.Images(library.Id, "&archived=false"));
		Assert.Equal(byName["2.png"], inbox.Id);
		Assert.Equal(set.Id, inbox.Set?.Id);
		Assert.Equal([byName["2.png"], byName["3.png"], byName["4.png"]], inbox.Set?.Images.Select(i => i.Id));

		var archived = Assert.Single(await kura.Images(library.Id, "&archived=true"));
		Assert.Equal(byName["1.png"], archived.Id);
		Assert.Equal([byName["1.png"]], archived.Set?.Images.Select(i => i.Id));
	}

	[Fact]
	public async Task Unfolded_listing_of_a_search_lists_only_a_sets_matching_images_where_the_first_of_them_sorts_with_neighbours()
	{
		TestMedia.Image(LibraryFolder, "top.png", 1, 400, 400);
		TestMedia.Image(LibraryFolder, "s1.png", 2, 300, 300);
		TestMedia.Image(LibraryFolder, "s2.png", 3, 50, 50);
		TestMedia.Image(LibraryFolder, "s3.png", 4, 500, 500);
		TestMedia.Image(LibraryFolder, "bottom.png", 5, 200, 200);

		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 5);
		var byName = (await kura.Images(library.Id)).ToDictionary(i => i.FileName, i => i.Id);
		await kura.MakeSet(library.Id, [byName["s1.png"], byName["s2.png"], byName["s3.png"]]);
		foreach (string name in new[] { "top.png", "s2.png", "s3.png" })
		{
			await kura.Tag(library.Id, byName[name], "chosen");
		}

		var matching = await kura.Images(library.Id, "&sort=resolution&q=chosen&fold=false");
		Assert.Equal(["top.png", "s2.png", "s3.png"], matching.Select(i => i.FileName));

		for (int i = 0; i < matching.Count; i++)
		{
			var details = await kura.Details(library.Id, matching[i].Id, "sort=resolution&q=chosen&fold=false&remaining=true");
			Assert.Equal(i > 0 ? matching[i - 1].Id : (int?)null, details.Previous?.Id);
			Assert.Equal(i + 1 < matching.Count ? matching[i + 1].Id : (int?)null, details.Next?.Id);
			Assert.Equal(matching.Count - i, details.Remaining);
		}
	}
}
