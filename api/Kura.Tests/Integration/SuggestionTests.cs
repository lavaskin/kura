using System.Net;
using System.Net.Http.Json;
using Kura.Data;
using Kura.Models;

namespace Kura.Tests.Integration;

public sealed class SuggestionTests : LibraryFolderTest
{
	private const string NamedMd5 = "0123456789abcdef0123456789abcdef";

	[Fact]
	public async Task Looking_up_the_inbox_suggests_each_posts_tags_and_rating_once_and_accepting_or_dismissing_them_leaves_none_waiting()
	{
		await using var danbooru = await StandInDanbooru.StartAsync();
		TestMedia.Image(LibraryFolder, "a.png", 1);
		TestMedia.Image(LibraryFolder, $"sample-{NamedMd5}.png", 2);
		TestMedia.Image(LibraryFolder, "archived.png", 3);
		TestMedia.Image(LibraryFolder, "unknown.png", 4);
		var kura = Start(services: danbooru.Use);
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 4);
		var images = (await kura.Images(library.Id)).ToDictionary(i => i.FileName);
		var a = images["a.png"];
		var archived = images["archived.png"];
		await KuraApp.Succeeded<ChangedImagesResponse>(await kura.ChangeImages(library.Id, new ChangeImagesRequest([archived.Id], true, null)));
		danbooru.Post(1, a.Md5, "q", artist: "some_artist", series: "genshin_impact", character: "hu_tao_(genshin_impact)", general: "long_hair rating:x");
		danbooru.Post(2, NamedMd5, "g", general: "smile");
		danbooru.Post(3, archived.Md5, "g", general: "smile");
		int huTao = (await kura.Tag(library.Id, archived.Id, "character:hu_tao")).TagId;
		await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/tags/{huTao}/aliases", new AddAliasRequest("hu_tao_(genshin_impact)"), KuraApp.Json);

		Assert.Empty(danbooru.Asked);
		Assert.Equal(new LastLookUpResponse(3, 2), await LookUp(kura, library.Id));

		Assert.DoesNotContain(archived.Md5, danbooru.Asked);
		var categories = await kura.CategoryIds(library.Id);
		var suggestions = (await kura.Details(library.Id, a.Id)).Suggestions;
		Assert.Equal((1, "https://example.com/1", Rating.Questionable), (suggestions.PostId, suggestions.Source, suggestions.Rating));
		Assert.Equal(
			[("some_artist", categories["artist"], null), ("genshin_impact", categories["series"], null), ("hu_tao", categories["character"], huTao), ("long_hair", categories["general"], (int?)null)],
			suggestions.Tags.Select(t => (t.Name, t.CategoryId, t.TagId)));
		Assert.Equal(["a.png", $"sample-{NamedMd5}.png"], await Found(kura, library.Id, "suggestions"));
		Assert.Equal(["archived.png", "unknown.png"], await Found(kura, library.Id, "-suggestions"));

		int asked = danbooru.Asked.Count;
		await LookUp(kura, library.Id, new LastLookUpResponse(0, 0));
		Assert.Equal(asked, danbooru.Asked.Count);

		int Id(string name) => suggestions.Tags.Single(t => t.Name == name).Id;
		var accepted = await Accept(kura, library.Id, a.Id, new AcceptSuggestionsRequest([Id("hu_tao"), Id("genshin_impact")], Rating: true));

		Assert.Equal(2, accepted.Given.Count);
		Assert.Equal(Rating.Questionable, accepted.Rating);
		Assert.Equal([("genshin_impact", TagSource.Suggestion), ("hu_tao", (TagSource?)TagSource.Suggestion)], accepted.Tags.Select(t => (t.Name, t.Source)));
		Assert.NotNull(accepted.Suggestions.Tags.Single(t => t.Name == "genshin_impact").TagId);
		Assert.Contains("a.png", await Found(kura, library.Id, "suggestions"));

		await kura.Tag(library.Id, a.Id, "long_hair");
		await Dismiss(kura, library.Id, a.Id, new DismissSuggestionsRequest([Id("some_artist")]));
		Assert.DoesNotContain("a.png", await Found(kura, library.Id, "suggestions"));
		await KuraApp.Refused(await PostAccept(kura, library.Id, a.Id, new AcceptSuggestionsRequest([Id("some_artist")])), HttpStatusCode.NotFound);
		await Dismiss(kura, library.Id, a.Id, new DismissSuggestionsRequest([Id("some_artist")], Dismissed: false));
		Assert.Contains("a.png", await Found(kura, library.Id, "suggestions"));
		await KuraApp.Refused(await PostAccept(kura, library.Id, a.Id, new AcceptSuggestionsRequest([9999])), HttpStatusCode.NotFound);

		await kura.DeleteImages(library.Id, [a.Id]);
		await kura.RestoreImages(library.Id, [a.Id]);
		Assert.Equal(1, (await kura.Details(library.Id, a.Id)).Suggestions.PostId);
		Assert.Contains("a.png", await Found(kura, library.Id, "suggestions"));
	}

	[Fact]
	public async Task A_rating_alone_waits_only_while_the_image_is_unrated_in_a_library_with_ratings_on()
	{
		await using var danbooru = await StandInDanbooru.StartAsync();
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start(services: danbooru.Use);
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		var image = (await kura.Images(library.Id)).Single();
		danbooru.Post(1, image.Md5, "s");
		await LookUp(kura, library.Id);

		Assert.Equal(["a.png"], await Found(kura, library.Id, "suggestions"));
		await Change(kura, library.Id, new ChangeLibraryRequest(false));
		Assert.Empty(await Found(kura, library.Id, "suggestions"));
		Assert.Null((await kura.Details(library.Id, image.Id)).Suggestions.Rating);
		await Change(kura, library.Id, new ChangeLibraryRequest(true));
		await Dismiss(kura, library.Id, image.Id, new DismissSuggestionsRequest(null, Rating: true));
		Assert.Empty(await Found(kura, library.Id, "suggestions"));
		Assert.Equal(Rating.Unrated, (await Accept(kura, library.Id, image.Id, new AcceptSuggestionsRequest(null, Rating: true))).Rating);
	}

	[Fact]
	public async Task Suggesting_only_existing_tags_leaves_new_ones_out_of_the_image_and_the_search_until_the_library_has_them()
	{
		await using var danbooru = await StandInDanbooru.StartAsync();
		TestMedia.Image(LibraryFolder, "a.png", 1);
		TestMedia.Image(LibraryFolder, "b.png", 2);
		var kura = Start(services: danbooru.Use);
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 2);
		var images = (await kura.Images(library.Id)).ToDictionary(i => i.FileName);
		var (a, b) = (images["a.png"], images["b.png"]);
		danbooru.Post(1, a.Md5, "", general: "smile hat");
		danbooru.Post(2, b.Md5, "", general: "hat headwear");
		await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/tags", new CreateTagRequest("smile", null), KuraApp.Json);
		await LookUp(kura, library.Id);
		Assert.Equal(["a.png", "b.png"], await Found(kura, library.Id, "suggestions"));

		await Change(kura, library.Id, new ChangeLibraryRequest(null, SuggestExistingOnly: true));
		Assert.True((await kura.Library(library.Id)).SuggestExistingOnly);
		Assert.Equal(["a.png"], await Found(kura, library.Id, "suggestions"));
		Assert.Equal(["smile"], (await kura.Details(library.Id, a.Id)).Suggestions.Tags.Select(t => t.Name));
		Assert.Empty((await kura.Details(library.Id, b.Id)).Suggestions.Tags);

		int smile = (await kura.Tag(library.Id, a.Id, "smile")).TagId;
		Assert.Empty(await Found(kura, library.Id, "suggestions"));
		await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/tags/{smile}/aliases", new AddAliasRequest("headwear"), KuraApp.Json);
		Assert.Equal(["b.png"], await Found(kura, library.Id, "suggestions"));

		await Change(kura, library.Id, new ChangeLibraryRequest(null, SuggestExistingOnly: false));
		Assert.Equal(["a.png", "b.png"], await Found(kura, library.Id, "suggestions"));
	}

	[Fact]
	public async Task Looking_up_automatically_asks_about_new_images_as_theyre_indexed_and_a_wider_choice_asks_about_archived_ones()
	{
		await using var danbooru = await StandInDanbooru.StartAsync();
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start(services: danbooru.Use);
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		var a = (await kura.Images(library.Id)).Single();
		await KuraApp.Succeeded<ChangedImagesResponse>(await kura.ChangeImages(library.Id, new ChangeImagesRequest([a.Id], true, null)));

		await Change(kura, library.Id, new ChangeLibraryRequest(null, LookUpAutomatically: true));
		TestMedia.Image(LibraryFolder, "b.png", 2);
		var b = (await kura.ImagesWhen(library.Id, images => images.Count == 2, "b.png")).Single(i => i.FileName == "b.png");
		await KuraApp.Eventually(() => Task.FromResult(danbooru.Asked.ToArray()), asked => asked.Contains(b.Md5), "b.png looked up");
		Assert.DoesNotContain(a.Md5, danbooru.Asked);

		await Change(kura, library.Id, new ChangeLibraryRequest(null, LookUpFrom: LookUpFrom.All));
		await KuraApp.Eventually(() => Task.FromResult(danbooru.Asked.ToArray()), asked => asked.Contains(a.Md5), "a.png looked up");
	}

	[Fact]
	public async Task A_lookup_danbooru_doesnt_answer_says_so_and_the_next_one_asks_about_the_same_images()
	{
		await using var danbooru = await StandInDanbooru.StartAsync();
		TestMedia.Image(LibraryFolder, "__hu_tao_genshin_impact_drawn_by_some_artist__" + NamedMd5 + ".png", 1);
		var kura = Start(services: danbooru.Use);
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		var image = (await kura.Images(library.Id)).Single();
		await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/tags", new CreateTagRequest("series:genshin_impact", null), KuraApp.Json);

		danbooru.Status = 503;
		await PostLookUp(kura, library.Id);
		var failed = await KuraApp.Eventually(() => kura.Library(library.Id), l => l.LookUpError is not null, "the lookup to fail");
		Assert.Contains("Danbooru", failed.LookUpError);
		Assert.Null(failed.LookingUp);
		Assert.Equal(3, danbooru.Requests);

		danbooru.Status = 200;
		Assert.Equal(new LastLookUpResponse(1, 1), await LookUp(kura, library.Id));
		Assert.Null((await kura.Library(library.Id)).LookUpError);
		var suggestions = (await kura.Details(library.Id, image.Id)).Suggestions;
		Assert.Null(suggestions.PostId);
		Assert.Equal(["some_artist", "genshin_impact", "hu_tao"], suggestions.Tags.Select(t => t.Name));
	}

	[Fact]
	public async Task A_lookup_that_fails_on_a_later_batch_retries_twice_and_carries_on_from_there()
	{
		await using var danbooru = await StandInDanbooru.StartAsync();
		for (int i = 1; i <= 51; i++)
		{
			TestMedia.Image(LibraryFolder, $"sample-{i:x32}.png", i);
		}

		var kura = Start(services: danbooru.Use);
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 51);

		danbooru.StatusFor = request => request == 1 ? 200 : 503;
		await PostLookUp(kura, library.Id);
		var failed = await KuraApp.Eventually(() => kura.Library(library.Id), l => l.LookUpError is not null, "the second batch to fail");
		Assert.Contains("Danbooru", failed.LookUpError);
		Assert.Equal(4, danbooru.Requests);
		Assert.Equal(100, danbooru.Asked.Count);

		danbooru.StatusFor = null;
		Assert.Equal(new LastLookUpResponse(1, 0), await LookUp(kura, library.Id));
		Assert.Equal(5, danbooru.Requests);
		Assert.Equal(102, danbooru.Asked.Count);
	}

	[Fact]
	public async Task Two_suggestions_aliased_to_one_tag_show_once_and_dismiss_together_and_a_new_prefix_drops_unsearchable_ones()
	{
		await using var danbooru = await StandInDanbooru.StartAsync();
		TestMedia.Image(LibraryFolder, "a.png", 1);
		TestMedia.Image(LibraryFolder, "b.png", 2);
		var kura = Start(services: danbooru.Use);
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 2);
		var images = (await kura.Images(library.Id)).ToDictionary(i => i.FileName);
		var (a, b) = (images["a.png"], images["b.png"]);
		danbooru.Post(1, a.Md5, "", general: "long_hair very_long_hair");
		danbooru.Post(2, b.Md5, "", series: "re:zero", general: "smile");
		var tag = await KuraApp.Succeeded<TagResponse>(await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/tags", new CreateTagRequest("long_hair", null), KuraApp.Json));
		await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/tags/{tag.Id}/aliases", new AddAliasRequest("very_long_hair"), KuraApp.Json);
		await LookUp(kura, library.Id);

		var shown = await KuraApp.Succeeded<ImageSuggestionsResponse>(await kura.Client.GetAsync($"/api/libraries/{library.Id}/images/{a.Id}/suggestions"));
		var only = Assert.Single(shown.Tags);
		Assert.Equal(("long_hair", tag.Id), (only.Name, only.TagId));

		await Dismiss(kura, library.Id, a.Id, new DismissSuggestionsRequest([only.Id]));
		Assert.DoesNotContain("a.png", await Found(kura, library.Id, "suggestions"));
		await Dismiss(kura, library.Id, a.Id, new DismissSuggestionsRequest([only.Id], Dismissed: false));
		Assert.Single((await kura.Details(library.Id, a.Id)).Suggestions.Tags);
		Assert.Contains("a.png", await Found(kura, library.Id, "suggestions"));

		await kura.DeleteImages(library.Id, [b.Id]);
		var categories = await kura.CategoryIds(library.Id);
		await KuraApp.Succeeded<List<CategoryResponse>>(await kura.Client.PostAsJsonAsync(
			$"/api/libraries/{library.Id}/categories/{categories["series"]}/prefixes",
			new AddPrefixRequest("re"),
			KuraApp.Json));
		await kura.RestoreImages(library.Id, [b.Id]);
		var remaining = (await kura.Details(library.Id, b.Id)).Suggestions.Tags;
		Assert.Equal(["smile"], remaining.Select(t => t.Name));
		await Accept(kura, library.Id, b.Id, new AcceptSuggestionsRequest([remaining[0].Id]));
		Assert.DoesNotContain("b.png", await Found(kura, library.Id, "suggestions"));

		await KuraApp.Refused(
			await kura.Client.PatchAsJsonAsync($"/api/libraries/{library.Id}", new ChangeLibraryRequest(null, LookUpFrom: (LookUpFrom)99), KuraApp.Json),
			HttpStatusCode.BadRequest);
	}

	[Fact]
	public async Task A_non_json_answer_from_danbooru_says_kura_cant_read_it()
	{
		await using var danbooru = await StandInDanbooru.StartAsync();
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start(services: danbooru.Use);
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);

		danbooru.Html = "<html><body>busy</body></html>";
		await PostLookUp(kura, library.Id);
		var failed = await KuraApp.Eventually(() => kura.Library(library.Id), l => l.LookUpError is not null, "the lookup to fail");
		Assert.Contains("can't read", failed.LookUpError);
	}

	private static async Task PostLookUp(KuraApp kura, string libraryId) =>
		Assert.Equal(HttpStatusCode.Accepted, (await kura.Client.PostAsync($"/api/libraries/{libraryId}/suggestions/look-up", null)).StatusCode);

	private static async Task<LastLookUpResponse> LookUp(KuraApp kura, string libraryId, LastLookUpResponse? expected = null)
	{
		await PostLookUp(kura, libraryId);
		return (await KuraApp.Eventually(
			() => kura.Library(libraryId),
			l => l.LookingUp is null && l.LastLookUp is not null && (expected is null || l.LastLookUp == expected),
			"the lookup to finish")).LastLookUp!;
	}

	private static async Task Change(KuraApp kura, string libraryId, ChangeLibraryRequest change) =>
		await KuraApp.Succeeded<LibraryResponse>(await kura.Client.PatchAsJsonAsync($"/api/libraries/{libraryId}", change, KuraApp.Json));

	private static Task<HttpResponseMessage> PostAccept(KuraApp kura, string libraryId, int imageId, AcceptSuggestionsRequest request) =>
		kura.Client.PostAsJsonAsync($"/api/libraries/{libraryId}/images/{imageId}/suggestions/accept", request, KuraApp.Json);

	private static async Task<AcceptedSuggestionsResponse> Accept(KuraApp kura, string libraryId, int imageId, AcceptSuggestionsRequest request) =>
		await KuraApp.Succeeded<AcceptedSuggestionsResponse>(await PostAccept(kura, libraryId, imageId, request));

	private static async Task<ImageSuggestionsResponse> Dismiss(KuraApp kura, string libraryId, int imageId, DismissSuggestionsRequest request) =>
		await KuraApp.Succeeded<ImageSuggestionsResponse>(
			await kura.Client.PostAsJsonAsync($"/api/libraries/{libraryId}/images/{imageId}/suggestions/dismiss", request, KuraApp.Json));

	private static async Task<List<string>> Found(KuraApp kura, string libraryId, string search) =>
		[.. (await kura.Images(libraryId, $"&q={Uri.EscapeDataString(search)}")).Select(i => i.FileName).Order(StringComparer.Ordinal)];
}
