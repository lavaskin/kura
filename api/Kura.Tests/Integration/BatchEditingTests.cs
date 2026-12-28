using System.Net;
using System.Net.Http.Json;
using Kura.Data;
using Kura.Models;

namespace Kura.Tests.Integration;

public sealed class BatchEditingTests : LibraryFolderTest
{
	private static readonly ImageListRequest Everything = new(null, null, null, null, null, null);

	[Fact]
	public async Task Images_chosen_by_their_ids_or_by_everything_a_search_matches_are_counted_rated_archived_and_deleted_in_one_request_each()
	{
		TestMedia.Image(LibraryFolder, "one.png", 1);
		TestMedia.Image(LibraryFolder, "two.png", 2);
		TestMedia.Image(LibraryFolder, "three.png", 3);
		TestMedia.Image(LibraryFolder, "four.png", 4);
		var (kura, library, images) = await StartIndexedAsync(4);
		var (one, two, three, four) = (images["one.png"], images["two.png"], images["three.png"], images["four.png"]);
		int huTao = (await kura.Tag(library.Id, one, "character:hu_tao")).TagId;
		await kura.Tag(library.Id, two, "hu_tao");
		await kura.Imply(library.Id, huTao, "series:genshin_impact");
		await kura.Tag(library.Id, three, "genshin_impact");
		await kura.ChangeImages(library.Id, new ChangeImagesRequest([one], null, Rating.Explicit));
		var genshin = new ImageListRequest(null, null, null, null, null, "genshin_impact");

		var byIds = await Selection(kura, library.Id, new ImageChoiceRequest([one, two, three]));
		var bySearch = await Selection(kura, library.Id, new ImageChoiceRequest(null, genshin));

		foreach (var selection in new[] { byIds, bySearch })
		{
			Assert.Equal((3, 3, 0, 3), (selection.Count, selection.Inbox, selection.Archived, selection.Files));
			Assert.Equal([(Rating.Unrated, 2), (Rating.Explicit, 1)], selection.Ratings.Select(r => (r.Rating, r.Count)));
			Assert.Equal(
				[("genshin_impact", 3, 1, "hu_tao"), ("hu_tao", 2, 2, "")],
				selection.Tags.Select(t => (t.Name, t.Count, t.Given, string.Join(",", t.ImpliedBy))));
		}

		int lowest = images.Values.Min();
		Assert.Equal(3, (await Count(kura, library.Id, "q=genshin_impact")).Count);
		Assert.Equal(1, (await Count(kura, library.Id, $"through={lowest}")).Count);

		var archived = await kura.ChangeImages(
			library.Id,
			new ChangeImagesRequest(null, true, null, genshin with { Archived = false }, images.Values.Max()));
		var rated = await kura.ChangeImages(
			library.Id,
			new ChangeImagesRequest(null, null, Rating.Explicit, genshin));

		Assert.Equal([(Listed(one, two, three), (bool?)false, (Rating?)null)], archived.Before.Select(b => (Listed([.. b.Ids]), b.Archived, b.Rating)));
		Assert.Equal(["four.png"], (await kura.Images(library.Id, "&archived=false")).Select(i => i.FileName));
		Assert.Equal([(Listed(two, three), (bool?)null, (Rating?)Rating.Unrated)], rated.Before.Select(b => (Listed([.. b.Ids]), b.Archived, b.Rating)));
		Assert.Equal(3, (await kura.Images(library.Id, "&q=rating:e")).Count);
		var throughLowest = await kura.ChangeImages(
			library.Id,
			new ChangeImagesRequest(null, null, Rating.General, Everything, lowest));
		Assert.Equal([lowest], throughLowest.Before.Single().Ids);

		Assert.Contains(
			"not both",
			await KuraApp.Refused(await kura.PatchImages(library.Id, new ChangeImagesRequest([one], true, null, genshin)), HttpStatusCode.BadRequest));
		Assert.Contains(
			"hu_taoo",
			await KuraApp.Refused(
				await kura.PatchImages(library.Id, new ChangeImagesRequest(null, true, null, genshin with { Search = "hu_taoo" })),
				HttpStatusCode.BadRequest));
		await KuraApp.Refused(
			await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/images/selection", new ImageChoiceRequest([]), KuraApp.Json),
			HttpStatusCode.BadRequest);

		var deleted = await KuraApp.Succeeded<DeletedImagesResponse>(await kura.Client.PostAsJsonAsync(
			$"/api/libraries/{library.Id}/images/delete",
			new DeleteImagesRequest(null, Everything with { Search = "-*" }),
			KuraApp.Json));

		Assert.Equal([four], deleted.Ids);
		Assert.Equal(3, (await kura.Library(library.Id)).ImageCount);
		Assert.False(File.Exists(Path.Combine(LibraryFolder, "four.png")));
	}

	[Fact]
	public async Task A_tag_given_to_many_images_by_search_goes_to_each_without_it_given_and_taking_it_off_again_leaves_it_where_its_implied()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		TestMedia.Image(LibraryFolder, "b.png", 2);
		TestMedia.Image(LibraryFolder, "c.png", 3);
		var (kura, library, images) = await StartIndexedAsync(3);
		var (a, b, c) = (images["a.png"], images["b.png"], images["c.png"]);
		int huTao = (await kura.Tag(library.Id, a, "character:hu_tao")).TagId;
		await kura.Imply(library.Id, huTao, "series:genshin_impact");
		int genshinImpact = (await kura.Tag(library.Id, b, "genshin_impact")).TagId;
		var all = new ImageChoiceRequest(null, Everything);

		var given = await AddTag(kura, library.Id, new TagImagesRequest(null, "genshin_impact", Matching: Everything));

		Assert.Equal(genshinImpact, given.TagId);
		Assert.Equal([.. new[] { a, c }.Order()], given.Ids);
		Assert.Equal(TagSource.Hand, (await kura.Details(library.Id, a)).Tags.Single(t => t.Name == "genshin_impact").Source);
		Assert.Equal(
			[("genshin_impact", 3, 3, 2, "hu_tao"), ("hu_tao", 1, 1, 1, "")],
			(await Selection(kura, library.Id, all)).Tags.Select(t => (t.Name, t.Count, t.Given, t.Removable, string.Join(",", t.ImpliedBy))));
		Assert.Equal(
			[("genshin_impact", 1, 1, 0, "hu_tao"), ("hu_tao", 1, 1, 1, "")],
			(await Selection(kura, library.Id, new ImageChoiceRequest([a]))).Tags.Select(t => (t.Name, t.Count, t.Given, t.Removable, string.Join(",", t.ImpliedBy))));

		var taken = await RemoveTag(kura, library.Id, new UntagImagesRequest(null, genshinImpact, Everything with { Search = "genshin_impact" }));

		Assert.Equal([.. new[] { a, b, c }.Order()], taken.Ids);
		var implied = (await kura.Details(library.Id, a)).Tags.Single(t => t.Name == "genshin_impact");
		Assert.Equal(((TagSource?)null, "hu_tao"), (implied.Source, string.Join(",", implied.ImpliedBy)));
		Assert.Empty((await kura.Details(library.Id, c)).Tags);
		Assert.Equal(
			[("genshin_impact", 1, 0, "hu_tao"), ("hu_tao", 1, 1, "")],
			(await Selection(kura, library.Id, all)).Tags.Select(t => (t.Name, t.Count, t.Given, string.Join(",", t.ImpliedBy))));

		var back = await AddTag(kura, library.Id, new TagImagesRequest(taken.Ids, null, genshinImpact));
		var made = await AddTag(kura, library.Id, new TagImagesRequest([b, c], "twin tails"));

		Assert.Equal(taken.Ids, back.Ids);
		Assert.Equal([("genshin_impact", 3, 3), ("hu_tao", 1, 1), ("twin_tails", 2, 2)], (await Selection(kura, library.Id, all)).Tags.Select(t => (t.Name, t.Count, t.Given)));
		Assert.Equal([a], (await AddTag(kura, library.Id, new TagImagesRequest([a, b, c], null, made.TagId))).Ids);
		await KuraApp.Refused(
			await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/images/tags", new TagImagesRequest([a], null, 999), KuraApp.Json),
			HttpStatusCode.NotFound);
		await KuraApp.Refused(
			await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/images/tags/remove", new UntagImagesRequest([a], 999), KuraApp.Json),
			HttpStatusCode.NotFound);
	}

	[Fact]
	public async Task Images_chosen_by_tens_of_thousands_of_ids_are_counted_tagged_rated_and_deleted_regression_more_ids_than_sqlite_has_variables_failed_with_a_500()
	{
		TestMedia.Image(LibraryFolder, "one.png", 1);
		TestMedia.Image(LibraryFolder, "two.png", 2);
		var kura = Start();
		var library = await kura.AddIndexed(LibraryFolder, 2);
		int[] there = [.. (await kura.Images(library.Id)).Select(i => i.Id).Order()];
		int[] many = [.. there, .. Enumerable.Range(1_000_000, 40_000)];

		var selection = await Selection(kura, library.Id, new ImageChoiceRequest(many));
		var tagged = await AddTag(kura, library.Id, new TagImagesRequest(many, "twin_tails"));
		var untagged = await RemoveTag(kura, library.Id, new UntagImagesRequest(many, tagged.TagId));
		var rated = await kura.ChangeImages(library.Id, new ChangeImagesRequest(many, true, Rating.Explicit));
		var deleted = await kura.DeleteImages(library.Id, many);

		Assert.Equal(2, selection.Count);
		Assert.Equal(there, tagged.Ids);
		Assert.Equal(there, untagged.Ids);
		Assert.Equal(there, rated.Before.Single().Ids);
		Assert.Equal(there, deleted.Ids);
		Assert.Equal(0, (await kura.Library(library.Id)).ImageCount);
	}

	[Fact]
	public async Task Tagging_only_images_that_arent_in_the_library_is_refused_and_makes_no_tag_regression_it_made_the_tag_with_no_images()
	{
		TestMedia.Image(LibraryFolder, "one.png", 1);
		var kura = Start();
		var library = await kura.AddIndexed(LibraryFolder, 1);
		int one = (await kura.Images(library.Id)).Single().Id;

		string refusal = await KuraApp.Refused(
			await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/images/tags", new TagImagesRequest([one + 1, one + 2], "twin_tails"), KuraApp.Json),
			HttpStatusCode.NotFound);
		var some = await AddTag(kura, library.Id, new TagImagesRequest([one, one + 1], "long_hair"));

		Assert.Contains("Couldn't find", refusal);
		Assert.Equal(["long_hair"], (await kura.Tags(library.Id)).Tags.Select(t => t.Name));
		Assert.Equal([one], some.Ids);
	}

	[Fact]
	public async Task Tagging_many_says_whether_it_made_the_tag_and_taking_it_off_them_deletes_it_only_when_asked_and_unused()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		TestMedia.Image(LibraryFolder, "b.png", 2);
		TestMedia.Image(LibraryFolder, "c.png", 3);
		var (kura, library, images) = await StartIndexedAsync(3);
		var (a, b, c) = (images["a.png"], images["b.png"], images["c.png"]);

		var made = await AddTag(kura, library.Id, new TagImagesRequest([a, b], "long_h"));
		var again = await AddTag(kura, library.Id, new TagImagesRequest([b, c], "long_h"));
		var byId = await AddTag(kura, library.Id, new TagImagesRequest([a], null, made.TagId));
		Assert.True(made.Created);
		Assert.False(again.Created);
		Assert.False(byId.Created);

		await RemoveTag(kura, library.Id, new UntagImagesRequest([a, b], made.TagId, DeleteIfUnused: true));
		Assert.Equal(["long_h"], (await kura.Details(library.Id, c)).Tags.Select(t => t.Name));
		await RemoveTag(kura, library.Id, new UntagImagesRequest([c], made.TagId));
		Assert.Equal(["long_h"], (await kura.Tags(library.Id)).Tags.Select(t => t.Name));

		await AddTag(kura, library.Id, new TagImagesRequest([a, b], null, made.TagId));
		var taken = await RemoveTag(kura, library.Id, new UntagImagesRequest([a, b], made.TagId, DeleteIfUnused: true));
		Assert.Equal([.. new[] { a, b }.Order()], taken.Ids);
		Assert.Empty((await kura.Tags(library.Id)).Tags);

		var described = await AddTag(kura, library.Id, new TagImagesRequest([a], "described"));
		Assert.Equal(HttpStatusCode.OK, (await kura.ChangeTag(library.Id, described.TagId, new ChangeTagRequest(null, null, "Keep me", null))).StatusCode);
		await RemoveTag(kura, library.Id, new UntagImagesRequest([a], described.TagId, DeleteIfUnused: true));
		Assert.Equal(["described"], (await kura.Tags(library.Id)).Tags.Select(t => t.Name));
	}

	private static string Listed(params int[] ids) => string.Join(",", ids.Order());

	private static async Task<SelectionResponse> Selection(KuraApp kura, string libraryId, ImageChoiceRequest choice) =>
		await KuraApp.Succeeded<SelectionResponse>(
			await kura.Client.PostAsJsonAsync($"/api/libraries/{libraryId}/images/selection", choice, KuraApp.Json));

	private static async Task<ImageCountResponse> Count(KuraApp kura, string libraryId, string query) =>
		await KuraApp.Succeeded<ImageCountResponse>(await kura.Client.GetAsync($"/api/libraries/{libraryId}/images/count?{query}"));

	private static async Task<TaggedImagesResponse> AddTag(KuraApp kura, string libraryId, TagImagesRequest request) =>
		await KuraApp.Succeeded<TaggedImagesResponse>(
			await kura.Client.PostAsJsonAsync($"/api/libraries/{libraryId}/images/tags", request, KuraApp.Json));

	private static async Task<TaggedImagesResponse> RemoveTag(KuraApp kura, string libraryId, UntagImagesRequest request) =>
		await KuraApp.Succeeded<TaggedImagesResponse>(
			await kura.Client.PostAsJsonAsync($"/api/libraries/{libraryId}/images/tags/remove", request, KuraApp.Json));
}
