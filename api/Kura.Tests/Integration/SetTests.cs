using System.Net;
using System.Net.Http.Json;
using Kura.Models;

namespace Kura.Tests.Integration;

public sealed class SetTests : LibraryFolderTest
{
	[Fact]
	public async Task Making_a_set_orders_by_file_name_with_numbers_in_order_adds_to_one_at_its_end_merges_two_keeping_the_firsts_order_and_refuses_fewer_than_two()
	{
		TestMedia.Image(LibraryFolder, "10.png", 1);
		TestMedia.Image(LibraryFolder, "2.png", 2);
		TestMedia.Image(LibraryFolder, "1.png", 3);
		TestMedia.Image(LibraryFolder, "extra_10.png", 4);
		TestMedia.Image(LibraryFolder, "extra_2.png", 5);
		TestMedia.Image(LibraryFolder, "b_1.png", 6);
		TestMedia.Image(LibraryFolder, "b_2.png", 7);
		TestMedia.Image(LibraryFolder, "tail.png", 8);

		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 8);
		var byName = (await kura.Images(library.Id)).ToDictionary(i => i.FileName, i => i.Id);

		var tooFew = await kura.PostSet(library.Id, new MakeSetRequest([byName["1.png"]]));
		Assert.Equal("Couldn't make a set: choose two images or more.", await KuraApp.Refused(tooFew, HttpStatusCode.BadRequest));
		var empty = await kura.PostSet(library.Id, new MakeSetRequest([]));
		Assert.Equal("Couldn't make a set: choose two images or more.", await KuraApp.Refused(empty, HttpStatusCode.BadRequest));
		var unknown = await kura.PostSet(library.Id, new MakeSetRequest([byName["1.png"], 9999]));
		Assert.Equal("Couldn't make a set: choose two images or more.", await KuraApp.Refused(unknown, HttpStatusCode.BadRequest));

		var first = await kura.MakeSet(library.Id, [byName["10.png"], byName["2.png"], byName["1.png"]]);
		Assert.Equal(
			[byName["1.png"], byName["2.png"], byName["10.png"]],
			first.Images.Select(i => i.Id));

		var extended = await kura.MakeSet(library.Id, [byName["extra_10.png"], byName["2.png"], byName["extra_2.png"]]);
		Assert.Equal(first.Id, extended.Id);
		Assert.Equal(
			[byName["1.png"], byName["2.png"], byName["10.png"], byName["extra_2.png"], byName["extra_10.png"]],
			extended.Images.Select(i => i.Id));

		var second = await kura.MakeSet(library.Id, [byName["b_2.png"], byName["b_1.png"]]);
		Assert.NotEqual(first.Id, second.Id);
		Assert.Equal([byName["b_1.png"], byName["b_2.png"]], second.Images.Select(i => i.Id));

		var merged = await kura.MakeSet(library.Id, [byName["b_2.png"], byName["tail.png"], byName["10.png"]]);
		Assert.Equal(second.Id, merged.Id);
		Assert.Equal(
			[byName["b_1.png"], byName["b_2.png"], byName["1.png"], byName["2.png"], byName["10.png"], byName["extra_2.png"], byName["extra_10.png"], byName["tail.png"]],
			merged.Images.Select(i => i.Id));
	}

	[Fact]
	public async Task Moving_an_image_reorders_the_set_before_the_base_or_to_the_end_and_refuses_images_outside_the_set()
	{
		TestMedia.Image(LibraryFolder, "1.png", 1);
		TestMedia.Image(LibraryFolder, "2.png", 2);
		TestMedia.Image(LibraryFolder, "3.png", 3);
		TestMedia.Image(LibraryFolder, "outside.png", 4);

		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 4);
		var byName = (await kura.Images(library.Id)).ToDictionary(i => i.FileName, i => i.Id);
		var set = await kura.MakeSet(library.Id, [byName["1.png"], byName["2.png"], byName["3.png"]]);

		var promoted = await kura.MoveInSet(library.Id, set.Id, byName["3.png"], byName["1.png"]);
		Assert.Equal([byName["3.png"], byName["1.png"], byName["2.png"]], promoted.Images.Select(i => i.Id));

		var toEnd = await kura.MoveInSet(library.Id, set.Id, byName["3.png"], null);
		Assert.Equal([byName["1.png"], byName["2.png"], byName["3.png"]], toEnd.Images.Select(i => i.Id));

		var outside = await kura.PatchSet(library.Id, set.Id, byName["outside.png"], byName["1.png"]);
		await KuraApp.Refused(outside, HttpStatusCode.BadRequest);
		var badBefore = await kura.PatchSet(library.Id, set.Id, byName["2.png"], byName["outside.png"]);
		await KuraApp.Refused(badBefore, HttpStatusCode.BadRequest);
		var missingSet = await kura.PatchSet(library.Id, 9999, byName["2.png"], null);
		await KuraApp.Refused(missingSet, HttpStatusCode.NotFound);
	}

	[Fact]
	public async Task Removing_or_deleting_images_promotes_the_next_base_ends_a_set_left_with_one_image_and_persists_across_restarts()
	{
		TestMedia.Image(LibraryFolder, "a1.png", 1);
		TestMedia.Image(LibraryFolder, "a2.png", 2);
		TestMedia.Image(LibraryFolder, "b1.png", 3);
		TestMedia.Image(LibraryFolder, "b2.png", 4);
		TestMedia.Image(LibraryFolder, "b3.png", 5);
		TestMedia.Image(LibraryFolder, "c1.png", 6);
		TestMedia.Image(LibraryFolder, "c2.png", 7);

		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 7);
		var byName = (await kura.Images(library.Id)).ToDictionary(i => i.FileName, i => i.Id);

		var setA = await kura.MakeSet(library.Id, [byName["a1.png"], byName["a2.png"]]);
		var setB = await kura.MakeSet(library.Id, [byName["b1.png"], byName["b2.png"], byName["b3.png"]]);
		var setC = await kura.MakeSet(library.Id, [byName["c1.png"], byName["c2.png"]]);

		var removed = await kura.RemoveFromSet(library.Id, [byName["a1.png"]]);
		Assert.Equal([setA.Id], removed.EndedSets);
		Assert.Null((await kura.Details(library.Id, byName["a1.png"])).Set);
		Assert.Null((await kura.Details(library.Id, byName["a2.png"])).Set);

		var deleteBase = await kura.DeleteImages(library.Id, [byName["b1.png"]]);
		Assert.Empty(deleteBase.EndedSets);
		var afterBaseDeleted = await kura.Details(library.Id, byName["b2.png"]);
		Assert.NotNull(afterBaseDeleted.Set);
		Assert.Equal(setB.Id, afterBaseDeleted.Set.Id);
		Assert.Equal([byName["b2.png"], byName["b3.png"]], afterBaseDeleted.Set.Images.Select(i => i.Id));

		var deleteSecondToLast = await kura.DeleteImages(library.Id, [byName["b2.png"]]);
		Assert.Equal([setB.Id], deleteSecondToLast.EndedSets);
		Assert.Null((await kura.Details(library.Id, byName["b3.png"])).Set);

		await StopAsync(kura);
		var restarted = Start();
		await restarted.Indexed(library.Id, 5);
		var persisted = await restarted.Details(library.Id, byName["c1.png"]);
		Assert.NotNull(persisted.Set);
		Assert.Equal(setC.Id, persisted.Set.Id);
		Assert.Equal([byName["c1.png"], byName["c2.png"]], persisted.Set.Images.Select(i => i.Id));
	}

	[Fact]
	public async Task Making_a_set_from_a_search_takes_every_image_it_matches_and_refuses_ids_and_a_search_together()
	{
		TestMedia.Image(LibraryFolder, "four/2.png", 1);
		TestMedia.Image(LibraryFolder, "four/10.png", 2);
		TestMedia.Image(LibraryFolder, "four/1.png", 3);
		TestMedia.Image(LibraryFolder, "other.png", 4);

		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 4);
		var byName = (await kura.Images(library.Id)).ToDictionary(i => i.FileName, i => i.Id);
		var four = new ImageListRequest(null, null, null, null, null, "folder:four");

		var both = await kura.PostSet(library.Id, new MakeSetRequest([byName["other.png"]], four));
		Assert.Equal(
			"Couldn't make a set: choose them by their ids or by a search, not both.",
			await KuraApp.Refused(both, HttpStatusCode.BadRequest));

		var set = await KuraApp.Succeeded<ImageSetResponse>(await kura.PostSet(library.Id, new MakeSetRequest(null, four)));
		Assert.Equal(["1.png", "2.png", "10.png"], set.Images.Select(i => i.FileName));
	}

	[Fact]
	public async Task Bringing_deleted_images_back_puts_them_in_their_place_in_their_set_and_makes_a_set_their_delete_ended_again()
	{
		TestMedia.Image(LibraryFolder, "a1.png", 1);
		TestMedia.Image(LibraryFolder, "a2.png", 2);
		TestMedia.Image(LibraryFolder, "a3.png", 3);
		TestMedia.Image(LibraryFolder, "b1.png", 4);
		TestMedia.Image(LibraryFolder, "b2.png", 5);

		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 5);
		var byName = (await kura.Images(library.Id)).ToDictionary(i => i.FileName, i => i.Id);
		var setA = await kura.MakeSet(library.Id, [byName["a1.png"], byName["a2.png"], byName["a3.png"]]);
		var setB = await kura.MakeSet(library.Id, [byName["b1.png"], byName["b2.png"]]);

		await kura.DeleteImages(library.Id, [byName["a2.png"]]);
		await kura.RestoreImages(library.Id, [byName["a2.png"]]);
		Assert.Equal(
			[byName["a1.png"], byName["a2.png"], byName["a3.png"]],
			(await kura.Details(library.Id, byName["a2.png"])).Set?.Images.Select(i => i.Id));

		await kura.DeleteImages(library.Id, [byName["b1.png"]]);
		await kura.RestoreImages(library.Id, [byName["b1.png"]]);
		var rebuilt = (await kura.Details(library.Id, byName["b1.png"])).Set;
		Assert.Equal(setB.Id, rebuilt?.Id);
		Assert.Equal([byName["b1.png"], byName["b2.png"]], rebuilt?.Images.Select(i => i.Id));

		Assert.Equal([setB.Id], (await kura.DeleteImages(library.Id, [byName["b1.png"], byName["b2.png"]])).EndedSets);
		await kura.RestoreImages(library.Id, [byName["b2.png"], byName["b1.png"]]);
		Assert.Equal([byName["b1.png"], byName["b2.png"]], (await kura.Details(library.Id, byName["b2.png"])).Set?.Images.Select(i => i.Id));

		await kura.DeleteImages(library.Id, [byName["b1.png"]]);
		var elsewhere = await kura.MakeSet(library.Id, [byName["b2.png"], byName["a3.png"]]);
		await kura.RestoreImages(library.Id, [byName["b1.png"]]);
		Assert.Null((await kura.Details(library.Id, byName["b1.png"])).Set);
		Assert.Equal(setA.Id, elsewhere.Id);
	}
}
