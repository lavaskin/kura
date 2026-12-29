using System.Net;
using System.Net.Http.Json;
using Kura.Data;
using Kura.Models;

namespace Kura.Tests.Integration;

public sealed class TaggingTests : LibraryFolderTest
{
	[Fact]
	public async Task Tagging_an_image_makes_new_tags_in_the_category_typed_and_an_alias_uses_its_tag()
	{
		TestMedia.Image(LibraryFolder, "first.png", 1);
		TestMedia.Image(LibraryFolder, "second.png", 2);
		var (kura, library, images) = await StartIndexedAsync(2);
		var (first, second) = (images["first.png"], images["second.png"]);

		var huTao = await kura.Tag(library.Id, first, "Character: Hu Tao");
		await kura.Tag(library.Id, first, "long hair");
		var details = await kura.Details(library.Id, first);
		var categories = await kura.CategoryIds(library.Id);

		Assert.Equal(
			[("hu_tao", categories["character"], 1, TagSource.Hand), ("long_hair", categories["general"], 1, TagSource.Hand)],
			details.Tags.Select(t => (t.Name, t.CategoryId, t.Count, t.Source!.Value)));
		Assert.Equal(huTao.TagId, details.Tags[0].Id);

		var aliased = await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/tags/{huTao.TagId}/aliases", new AddAliasRequest("HuTao"), KuraApp.Json);
		Assert.Equal(HttpStatusCode.NoContent, aliased.StatusCode);
		var tagged = await kura.Tag(library.Id, second, "hutao");

		Assert.Equal(huTao.TagId, tagged.TagId);
		Assert.Equal([("hu_tao", 2)], tagged.Tags.Select(t => (t.Name, t.Count)));
		Assert.Equal(["hutao"], (await kura.TagDetails(library.Id, huTao.TagId)).Aliases);
		Assert.Contains("start with -", await KuraApp.Refused(await kura.AddTag(library.Id, first, "-swimsuit"), HttpStatusCode.BadRequest));
		Assert.Contains(
			"already a tag called long_hair",
			await KuraApp.Refused(
				await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/tags/{huTao.TagId}/aliases", new AddAliasRequest("long_hair"), KuraApp.Json),
				HttpStatusCode.Conflict));

		var longHair = details.Tags[1].Id;
		var byId = await KuraApp.Succeeded<ImageTagsResponse>(
			await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/images/{second}/tags", new AddImageTagRequest(null, longHair), KuraApp.Json));
		Assert.Equal(longHair, byId.TagId);
		Assert.Equal(["hu_tao", "long_hair"], byId.Tags.Select(t => t.Name));
		Assert.Equal(
			HttpStatusCode.NotFound,
			(await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/images/{second}/tags", new AddImageTagRequest(null, 999), KuraApp.Json)).StatusCode);
		Assert.Equal(["hu_tao"], (await kura.Untag(library.Id, first, longHair)).Tags.Select(t => t.Name));
		Assert.Equal(["hu_tao"], (await kura.Untag(library.Id, first, longHair)).Tags.Select(t => t.Name));
	}

	[Fact]
	public async Task A_library_with_ratings_off_refuses_rating_its_images_across_restarts_and_they_keep_the_ratings_they_had()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		Assert.True(library.Ratings);
		await kura.Indexed(library.Id, 1);
		int image = (await kura.Images(library.Id)).Single().Id;
		Assert.Equal(HttpStatusCode.OK, (await Rate(kura, library.Id, image, Rating.Explicit)).StatusCode);

		var off = await kura.ChangeLibrary(library.Id, new ChangeLibraryRequest(false));

		Assert.False(off.Ratings);
		Assert.Equal(
			"Couldn't rate the images: ratings are off in this library. Turn them on in its settings.",
			await KuraApp.Refused(await Rate(kura, library.Id, image, Rating.General), HttpStatusCode.Conflict));
		Assert.Equal(Rating.Explicit, (await kura.Details(library.Id, image)).Image.Rating);

		await StopAsync(kura);
		var again = Start();
		var reopened = await KuraApp.Eventually(() => again.Library(library.Id), l => l.State == LibraryState.Ready, "the library to open again");

		Assert.False(reopened.Ratings);
		Assert.Equal(HttpStatusCode.Conflict, (await Rate(again, library.Id, image, Rating.General)).StatusCode);
		var on = await again.ChangeLibrary(library.Id, new ChangeLibraryRequest(true));
		Assert.True(on.Ratings);
		Assert.Equal(HttpStatusCode.OK, (await Rate(again, library.Id, image, Rating.General)).StatusCode);
		Assert.Equal(Rating.General, (await again.Details(library.Id, image)).Image.Rating);
	}

	[Fact]
	public async Task Implied_tags_follow_implications_across_levels_and_stay_until_what_implies_them_goes()
	{
		TestMedia.Image(LibraryFolder, "first.png", 1);
		TestMedia.Image(LibraryFolder, "second.png", 2);
		var (kura, library, images) = await StartIndexedAsync(2);
		var (first, second) = (images["first.png"], images["second.png"]);
		int huTao = (await kura.Tag(library.Id, first, "character:hu_tao")).TagId;

		await kura.Imply(library.Id, huTao, "series:genshin_impact");
		int genshinImpact = (await kura.FindTag(library.Id, "genshin_impact")).Id;
		await kura.Imply(library.Id, genshinImpact, "mihoyo");
		await kura.Tag(library.Id, second, "genshin_impact");

		var tags = (await kura.Details(library.Id, first)).Tags;
		Assert.Equal(
			[("genshin_impact", (TagSource?)null, "hu_tao"), ("hu_tao", TagSource.Hand, ""), ("mihoyo", null, "hu_tao")],
			tags.Select(t => (t.Name, t.Source, string.Join(",", t.ImpliedBy))));
		int mihoyo = tags.Single(t => t.Name == "mihoyo").Id;
		Assert.Equal(["genshin_impact", "mihoyo"], (await kura.Details(library.Id, second)).Tags.Select(t => t.Name));

		string refusal = await KuraApp.Refused(
			await kura.Client.DeleteAsync($"/api/libraries/{library.Id}/images/{first}/tags/{mihoyo}"),
			HttpStatusCode.Conflict);
		Assert.Equal("Couldn't remove mihoyo: hu_tao implies it.", refusal);

		await kura.Tag(library.Id, second, "hu_tao");
		var stillImplied = (await kura.Untag(library.Id, second, genshinImpact)).Tags.Single(t => t.Name == "genshin_impact");
		Assert.Null(stillImplied.Source);
		Assert.Equal(["hu_tao"], stillImplied.ImpliedBy);

		Assert.Equal(
			"Couldn't add the implication: mihoyo → hu_tao → genshin_impact → mihoyo would make a loop.",
			await KuraApp.Refused(await kura.AddParent(library.Id, mihoyo, "hu_tao"), HttpStatusCode.Conflict));

		var removed = await kura.Client.DeleteAsync($"/api/libraries/{library.Id}/tags/{genshinImpact}/parents/{mihoyo}");
		Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
		Assert.Equal(["genshin_impact", "hu_tao"], (await kura.Details(library.Id, first)).Tags.Select(t => t.Name));

		Assert.Empty((await kura.Untag(library.Id, first, huTao)).Tags);
		Assert.Equal(["genshin_impact", "hu_tao"], (await kura.Details(library.Id, second)).Tags.Select(t => t.Name));
	}

	[Fact]
	public async Task Tagging_says_whether_it_made_the_tag_and_taking_it_off_deletes_it_only_when_asked_and_unused()
	{
		TestMedia.Image(LibraryFolder, "first.png", 1);
		TestMedia.Image(LibraryFolder, "second.png", 2);
		var (kura, library, images) = await StartIndexedAsync(2);
		var (first, second) = (images["first.png"], images["second.png"]);

		var made = await kura.Tag(library.Id, first, "hu_t");
		Assert.True(made.Created);
		Assert.False((await kura.Tag(library.Id, second, "hu_t")).Created);
		var byId = await KuraApp.Succeeded<ImageTagsResponse>(
			await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/images/{first}/tags", new AddImageTagRequest(null, made.TagId), KuraApp.Json));
		Assert.False(byId.Created);

		Assert.False((await kura.Untag(library.Id, second, made.TagId, deleteIfUnused: true)).Deleted);
		Assert.False((await kura.Untag(library.Id, first, made.TagId)).Deleted);
		Assert.Equal(["hu_t"], await TagNames(kura, library.Id));
		await kura.Tag(library.Id, first, "hu_t");
		var deleted = await kura.Untag(library.Id, first, made.TagId, deleteIfUnused: true);
		Assert.True(deleted.Deleted);
		Assert.Empty(deleted.Tags);
		Assert.Empty(await TagNames(kura, library.Id));

		var ids = new Dictionary<string, int>();
		foreach (string name in new[] { "has_alias", "has_description", "implies_other", "on_bucket", "on_preset" })
		{
			ids[name] = (await kura.Tag(library.Id, first, name)).TagId;
		}

		Assert.Equal(HttpStatusCode.NoContent, (await kura.Client.PostAsJsonAsync(
			$"/api/libraries/{library.Id}/tags/{ids["has_alias"]}/aliases",
			new AddAliasRequest("other_name"),
			KuraApp.Json)).StatusCode);
		Assert.False((await kura.Tag(library.Id, second, "other_name")).Created);
		await kura.Untag(library.Id, second, ids["has_alias"]);
		Assert.Equal(HttpStatusCode.OK, (await kura.ChangeTag(library.Id, ids["has_description"], new ChangeTagRequest(null, null, "Keep me", null))).StatusCode);
		await kura.Imply(library.Id, ids["implies_other"], "implied");
		await KuraApp.Succeeded<List<BucketResponse>>(
			await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/buckets", new AddBucketRequest("on_bucket"), KuraApp.Json));
		await KuraApp.Succeeded<List<PresetResponse>>(
			await kura.Client.PutAsJsonAsync($"/api/libraries/{library.Id}/presets/1", new SetPresetRequest("on_preset"), KuraApp.Json));

		foreach (int id in ids.Values)
		{
			Assert.False((await kura.Untag(library.Id, first, id, deleteIfUnused: true)).Deleted);
		}

		Assert.Empty((await kura.Details(library.Id, first)).Tags);
		Assert.Equal(["has_alias", "has_description", "implied", "implies_other", "on_bucket", "on_preset"], await TagNames(kura, library.Id));
	}

	private static async Task<IEnumerable<string>> TagNames(KuraApp kura, string libraryId) =>
		(await kura.Tags(libraryId, "sort=name")).Tags.Select(t => t.Name);

	private static Task<HttpResponseMessage> Rate(KuraApp kura, string libraryId, int image, Rating rating) =>
		kura.PatchImages(libraryId, new ChangeImagesRequest([image], Archived: null, rating));
}
