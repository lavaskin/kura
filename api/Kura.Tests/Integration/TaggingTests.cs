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
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 2);
		var images = (await kura.Images(library.Id)).ToDictionary(i => i.FileName, i => i.Id);
		int first = images["first.png"];
		int second = images["second.png"];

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

		var rated = await kura.Client.PatchAsJsonAsync(
			$"/api/libraries/{library.Id}/images",
			new ChangeImagesRequest([first], Archived: null, Rating.Explicit),
			KuraApp.Json);

		Assert.Equal(HttpStatusCode.NoContent, rated.StatusCode);
		Assert.Equal(Rating.Explicit, (await kura.Details(library.Id, first)).Image.Rating);
		Assert.Equal(Rating.Unrated, (await kura.Details(library.Id, second)).Image.Rating);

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
		Assert.Equal(HttpStatusCode.NoContent, (await Rate(kura, library.Id, image, Rating.Explicit)).StatusCode);

		var off = await KuraApp.Succeeded<LibraryResponse>(
			await kura.Client.PatchAsJsonAsync($"/api/libraries/{library.Id}", new ChangeLibraryRequest(false), KuraApp.Json));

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
		var on = await KuraApp.Succeeded<LibraryResponse>(
			await again.Client.PatchAsJsonAsync($"/api/libraries/{library.Id}", new ChangeLibraryRequest(true), KuraApp.Json));
		Assert.True(on.Ratings);
		Assert.Equal(HttpStatusCode.NoContent, (await Rate(again, library.Id, image, Rating.General)).StatusCode);
		Assert.Equal(Rating.General, (await again.Details(library.Id, image)).Image.Rating);
	}

	[Fact]
	public async Task Implied_tags_follow_implications_across_levels_and_stay_until_what_implies_them_goes()
	{
		TestMedia.Image(LibraryFolder, "first.png", 1);
		TestMedia.Image(LibraryFolder, "second.png", 2);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 2);
		var images = (await kura.Images(library.Id)).ToDictionary(i => i.FileName, i => i.Id);
		int first = images["first.png"];
		int second = images["second.png"];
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

	private static Task<HttpResponseMessage> Rate(KuraApp kura, string libraryId, int image, Rating rating) =>
		kura.ChangeImages(libraryId, new ChangeImagesRequest([image], Archived: null, rating));
}
