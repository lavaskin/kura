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
		var library = await kura.AddIndexed(LibraryFolder, 4);
		var images = (await kura.Images(library.Id)).ToDictionary(i => i.FileName);
		var a = images["a.png"];
		var archived = images["archived.png"];
		await kura.ChangeImages(library.Id, new ChangeImagesRequest([archived.Id], true, null));
		danbooru.Post(1, a.Md5, "q", artist: "some_artist", series: "genshin_impact", character: "hu_tao_(genshin_impact)", general: "long_hair rating:x");
		danbooru.Post(2, NamedMd5, "g", general: "smile");
		danbooru.Post(3, archived.Md5, "g", general: "smile");
		int huTao = (await kura.Tag(library.Id, archived.Id, "character:hu_tao")).TagId;
		await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/tags/{huTao}/aliases", new AddAliasRequest("hu_tao_(genshin_impact)"), KuraApp.Json);

		Assert.Empty(danbooru.Asked);
		Assert.Equal(new LastLookUpResponse(3, 2), await kura.LookUp(library.Id));

		Assert.DoesNotContain(archived.Md5, danbooru.Asked);
		var categories = await kura.CategoryIds(library.Id);
		var suggestions = (await kura.Details(library.Id, a.Id)).Suggestions;
		Assert.Equal((1, Rating.Questionable), (suggestions.PostId, suggestions.Rating));
		Assert.Equal(
			[("some_artist", categories["artist"], null), ("genshin_impact", categories["series"], null), ("hu_tao", categories["character"], huTao), ("long_hair", categories["general"], (int?)null)],
			suggestions.Tags.Select(t => (t.Name, t.CategoryId, t.TagId)));
		Assert.Equal(["a.png", $"sample-{NamedMd5}.png"], await kura.Found(library.Id, "suggestions"));
		Assert.Equal(["archived.png", "unknown.png"], await kura.Found(library.Id, "-suggestions"));

		int asked = danbooru.Asked.Count;
		await kura.LookUp(library.Id, new LastLookUpResponse(0, 0));
		Assert.Equal(asked, danbooru.Asked.Count);

		int Id(string name) => suggestions.Tags.Single(t => t.Name == name).Id;
		var accepted = await Accept(kura, library.Id, a.Id, new AcceptSuggestionsRequest([Id("hu_tao"), Id("genshin_impact")], Rating: true));

		Assert.Equal(2, accepted.Given.Count);
		Assert.Equal(Rating.Questionable, accepted.Rating);
		Assert.Equal([("genshin_impact", TagSource.Suggestion), ("hu_tao", (TagSource?)TagSource.Suggestion)], accepted.Tags.Select(t => (t.Name, t.Source)));
		Assert.NotNull(accepted.Suggestions.Tags.Single(t => t.Name == "genshin_impact").TagId);
		Assert.Contains("a.png", await kura.Found(library.Id, "suggestions"));

		await kura.Tag(library.Id, a.Id, "long_hair");
		await Dismiss(kura, library.Id, a.Id, new DismissSuggestionsRequest([Id("some_artist")]));
		Assert.DoesNotContain("a.png", await kura.Found(library.Id, "suggestions"));
		await KuraApp.Refused(await PostAccept(kura, library.Id, a.Id, new AcceptSuggestionsRequest([Id("some_artist")])), HttpStatusCode.NotFound);
		await Dismiss(kura, library.Id, a.Id, new DismissSuggestionsRequest([Id("some_artist")], Dismissed: false));
		Assert.Contains("a.png", await kura.Found(library.Id, "suggestions"));
		await KuraApp.Refused(await PostAccept(kura, library.Id, a.Id, new AcceptSuggestionsRequest([9999])), HttpStatusCode.NotFound);

		await kura.DeleteImages(library.Id, [a.Id]);
		await kura.RestoreImages(library.Id, [a.Id]);
		Assert.Equal(1, (await kura.Details(library.Id, a.Id)).Suggestions.PostId);
		Assert.Contains("a.png", await kura.Found(library.Id, "suggestions"));
	}

	[Fact]
	public async Task A_rating_alone_waits_only_while_the_image_is_unrated_in_a_library_with_ratings_on()
	{
		await using var danbooru = await StandInDanbooru.StartAsync();
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start(services: danbooru.Use);
		var library = await kura.AddIndexed(LibraryFolder, 1);
		var image = (await kura.Images(library.Id)).Single();
		danbooru.Post(1, image.Md5, "s");
		await kura.LookUp(library.Id);

		Assert.Equal(["a.png"], await kura.Found(library.Id, "suggestions"));
		await kura.ChangeLibrary(library.Id, new ChangeLibraryRequest(false));
		Assert.Empty(await kura.Found(library.Id, "suggestions"));
		Assert.Null((await kura.Details(library.Id, image.Id)).Suggestions.Rating);
		await kura.ChangeLibrary(library.Id, new ChangeLibraryRequest(true));
		await Dismiss(kura, library.Id, image.Id, new DismissSuggestionsRequest(null, Rating: true));
		Assert.Empty(await kura.Found(library.Id, "suggestions"));
		Assert.Equal(Rating.Unrated, (await Accept(kura, library.Id, image.Id, new AcceptSuggestionsRequest(null, Rating: true))).Rating);
	}

	[Fact]
	public async Task Suggesting_only_existing_tags_leaves_new_ones_out_of_the_image_and_the_search_until_the_library_has_them()
	{
		await using var danbooru = await StandInDanbooru.StartAsync();
		TestMedia.Image(LibraryFolder, "a.png", 1);
		TestMedia.Image(LibraryFolder, "b.png", 2);
		var kura = Start(services: danbooru.Use);
		var library = await kura.AddIndexed(LibraryFolder, 2);
		var images = (await kura.Images(library.Id)).ToDictionary(i => i.FileName);
		var (a, b) = (images["a.png"], images["b.png"]);
		danbooru.Post(1, a.Md5, "", general: "smile hat");
		danbooru.Post(2, b.Md5, "", general: "hat headwear");
		await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/tags", new CreateTagRequest("smile", null), KuraApp.Json);
		await kura.LookUp(library.Id);
		Assert.Equal(["a.png", "b.png"], await kura.Found(library.Id, "suggestions"));

		await kura.ChangeLibrary(library.Id, new ChangeLibraryRequest(null, SuggestExistingOnly: true));
		Assert.True((await kura.Library(library.Id)).SuggestExistingOnly);
		Assert.Equal(["a.png"], await kura.Found(library.Id, "suggestions"));
		Assert.Equal(["smile"], (await kura.Details(library.Id, a.Id)).Suggestions.Tags.Select(t => t.Name));
		Assert.Empty((await kura.Details(library.Id, b.Id)).Suggestions.Tags);

		int smile = (await kura.Tag(library.Id, a.Id, "smile")).TagId;
		Assert.Empty(await kura.Found(library.Id, "suggestions"));
		await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/tags/{smile}/aliases", new AddAliasRequest("headwear"), KuraApp.Json);
		Assert.Equal(["b.png"], await kura.Found(library.Id, "suggestions"));

		await kura.ChangeLibrary(library.Id, new ChangeLibraryRequest(null, SuggestExistingOnly: false));
		Assert.Equal(["a.png", "b.png"], await kura.Found(library.Id, "suggestions"));
	}

	[Fact]
	public async Task Looking_up_automatically_asks_about_new_images_as_theyre_indexed_and_a_wider_choice_asks_about_archived_ones()
	{
		await using var danbooru = await StandInDanbooru.StartAsync();
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start(services: danbooru.Use);
		var library = await kura.AddIndexed(LibraryFolder, 1);
		var a = (await kura.Images(library.Id)).Single();
		await kura.ChangeImages(library.Id, new ChangeImagesRequest([a.Id], true, null));

		await kura.ChangeLibrary(library.Id, new ChangeLibraryRequest(null, LookUpAutomatically: true));
		TestMedia.Image(LibraryFolder, "b.png", 2);
		var b = (await kura.ImagesWhen(library.Id, images => images.Count == 2, "b.png")).Single(i => i.FileName == "b.png");
		await KuraApp.Eventually(() => Task.FromResult(danbooru.Asked.ToArray()), asked => asked.Contains(b.Md5), "b.png looked up");
		Assert.DoesNotContain(a.Md5, danbooru.Asked);

		await kura.ChangeLibrary(library.Id, new ChangeLibraryRequest(null, LookUpFrom: LookUpFrom.All));
		await KuraApp.Eventually(() => Task.FromResult(danbooru.Asked.ToArray()), asked => asked.Contains(a.Md5), "a.png looked up");
	}

	[Fact]
	public async Task A_lookup_danbooru_doesnt_answer_says_so_and_the_next_one_asks_about_the_same_images()
	{
		await using var danbooru = await StandInDanbooru.StartAsync();
		TestMedia.Image(LibraryFolder, "__hu_tao_genshin_impact_drawn_by_some_artist__" + NamedMd5 + ".png", 1);
		var kura = Start(services: danbooru.Use);
		var library = await kura.AddIndexed(LibraryFolder, 1);
		var image = (await kura.Images(library.Id)).Single();
		await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/tags", new CreateTagRequest("series:genshin_impact", null), KuraApp.Json);

		danbooru.StatusFor = _ => 503;
		await kura.PostLookUp(library.Id);
		var failed = await KuraApp.Eventually(() => kura.Library(library.Id), l => l.LookUpError is not null, "the lookup to fail");
		Assert.Contains("Danbooru", failed.LookUpError);
		Assert.Null(failed.LookingUp);
		Assert.Equal(3, danbooru.Requests);

		danbooru.StatusFor = null;
		Assert.Equal(new LastLookUpResponse(1, 1), await kura.LookUp(library.Id));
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
		var library = await kura.AddIndexed(LibraryFolder, 51);

		danbooru.StatusFor = request => request == 1 ? 200 : 503;
		await kura.PostLookUp(library.Id);
		var failed = await KuraApp.Eventually(() => kura.Library(library.Id), l => l.LookUpError is not null, "the second batch to fail");
		Assert.Contains("Danbooru", failed.LookUpError);
		Assert.Equal(4, danbooru.Requests);
		Assert.Equal(100, danbooru.Asked.Count);

		danbooru.StatusFor = null;
		Assert.Equal(new LastLookUpResponse(1, 0), await kura.LookUp(library.Id));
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
		var library = await kura.AddIndexed(LibraryFolder, 2);
		var images = (await kura.Images(library.Id)).ToDictionary(i => i.FileName);
		var (a, b) = (images["a.png"], images["b.png"]);
		danbooru.Post(1, a.Md5, "", general: "long_hair very_long_hair");
		danbooru.Post(2, b.Md5, "", series: "re:zero", general: "smile");
		var tag = await KuraApp.Succeeded<TagResponse>(await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/tags", new CreateTagRequest("long_hair", null), KuraApp.Json));
		await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/tags/{tag.Id}/aliases", new AddAliasRequest("very_long_hair"), KuraApp.Json);
		await kura.LookUp(library.Id);

		var shown = await KuraApp.Succeeded<ImageSuggestionsResponse>(await kura.Client.GetAsync($"/api/libraries/{library.Id}/images/{a.Id}/suggestions"));
		var only = Assert.Single(shown.Tags);
		Assert.Equal(("long_hair", tag.Id), (only.Name, only.TagId));

		await Dismiss(kura, library.Id, a.Id, new DismissSuggestionsRequest([only.Id]));
		Assert.DoesNotContain("a.png", await kura.Found(library.Id, "suggestions"));
		await Dismiss(kura, library.Id, a.Id, new DismissSuggestionsRequest([only.Id], Dismissed: false));
		Assert.Single((await kura.Details(library.Id, a.Id)).Suggestions.Tags);
		Assert.Contains("a.png", await kura.Found(library.Id, "suggestions"));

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
		Assert.DoesNotContain("b.png", await kura.Found(library.Id, "suggestions"));

		await KuraApp.Refused(
			await kura.PatchLibrary(library.Id, new ChangeLibraryRequest(null, LookUpFrom: (LookUpFrom)99)),
			HttpStatusCode.BadRequest);
	}

	[Fact]
	public async Task A_non_json_answer_from_danbooru_says_kura_cant_read_it()
	{
		await using var danbooru = await StandInDanbooru.StartAsync();
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start(services: danbooru.Use);
		var library = await kura.AddIndexed(LibraryFolder, 1);

		danbooru.Html = "<html><body>busy</body></html>";
		await kura.PostLookUp(library.Id);
		var failed = await KuraApp.Eventually(() => kura.Library(library.Id), l => l.LookUpError is not null, "the lookup to fail");
		Assert.Contains("can't read", failed.LookUpError);
	}

	[Fact]
	public async Task Accepting_returns_newly_created_tags_and_undoing_removes_them_restores_rating_and_refreshes_suggestions()
	{
		await using var danbooru = await StandInDanbooru.StartAsync();
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start(services: danbooru.Use);
		var library = await kura.AddIndexed(LibraryFolder, 1);
		var image = (await kura.Images(library.Id)).Single();
		danbooru.Post(1, image.Md5, "q", series: "genshin_impact", general: "smile long_hair");
		var smile = await KuraApp.Succeeded<TagResponse>(await kura.Client.PostAsJsonAsync(
			$"/api/libraries/{library.Id}/tags",
			new CreateTagRequest("smile", null),
			KuraApp.Json));
		await kura.LookUp(library.Id);

		var suggestions = (await kura.Details(library.Id, image.Id)).Suggestions;
		var accepted = await Accept(kura, library.Id, image.Id, new AcceptSuggestionsRequest([.. suggestions.Tags.Select(t => t.Id)], Rating: true));
		int genshinId = accepted.Tags.Single(t => t.Name == "genshin_impact").Id;
		int longHairId = accepted.Tags.Single(t => t.Name == "long_hair").Id;

		Assert.Equal(((int[])[genshinId, longHairId, smile.Id]).Order(), accepted.Given.Order());
		Assert.Equal(((int[])[genshinId, longHairId]).Order(), accepted.Created.Order());
		Assert.Equal(Rating.Questionable, accepted.Rating);
		Assert.All(accepted.Suggestions.Tags, tag => Assert.NotNull(tag.TagId));

		var undone = await Undo(kura, library.Id, image.Id, new UndoSuggestionsRequest(accepted.Given, accepted.Created, Rating.Unrated));

		Assert.Equal(Rating.Unrated, undone.Rating);
		Assert.Empty(undone.Tags);
		Assert.Equal(Rating.Questionable, undone.Suggestions.Rating);
		Assert.Null(undone.Suggestions.Tags.Single(t => t.Name == "genshin_impact").TagId);
		Assert.Null(undone.Suggestions.Tags.Single(t => t.Name == "long_hair").TagId);
		Assert.Equal(smile.Id, undone.Suggestions.Tags.Single(t => t.Name == "smile").TagId);
		Assert.Equal(["smile"], await TagNames(kura, library.Id));
		Assert.Equal(["a.png"], await kura.Found(library.Id, "suggestions"));

		var reaccepted = await Accept(kura, library.Id, image.Id, new AcceptSuggestionsRequest([suggestions.Tags.Single(t => t.Name == "genshin_impact").Id], Rating: true));
		await kura.ChangeLibrary(library.Id, new ChangeLibraryRequest(false));
		var undoneWithoutRatings = await Undo(kura, library.Id, image.Id, new UndoSuggestionsRequest(reaccepted.Given, reaccepted.Created, Rating.Unrated));
		Assert.Equal(Rating.Questionable, undoneWithoutRatings.Rating);
		Assert.Empty(undoneWithoutRatings.Tags);
		Assert.Equal(["smile"], await TagNames(kura, library.Id));
	}

	[Fact]
	public async Task Undoing_keeps_created_tags_used_elsewhere_or_edited_and_deletes_the_rest()
	{
		await using var danbooru = await StandInDanbooru.StartAsync();
		TestMedia.Image(LibraryFolder, "a.png", 1);
		TestMedia.Image(LibraryFolder, "b.png", 2);
		TestMedia.Image(LibraryFolder, "sub/c.png", 3);
		var kura = Start(services: danbooru.Use);
		var library = await kura.AddIndexed(LibraryFolder, 3);
		var images = (await kura.Images(library.Id)).ToDictionary(i => i.FileName);
		var (a, b, c) = (images["a.png"], images["b.png"], images["c.png"]);
		danbooru.Post(
			1,
			a.Md5,
			"",
			general: "used_on_other has_alias implies_other implied_by_other has_description on_preset on_bucket on_addition on_import truly_unused");
		await kura.LookUp(library.Id);

		var suggestions = (await kura.Details(library.Id, a.Id)).Suggestions;
		var accepted = await Accept(kura, library.Id, a.Id, new AcceptSuggestionsRequest([.. suggestions.Tags.Select(t => t.Id)]));
		Assert.Equal(10, accepted.Created.Count);
		var tagIds = accepted.Tags.ToDictionary(t => t.Name, t => t.Id);

		await kura.Tag(library.Id, b.Id, "used_on_other");
		Assert.Equal(HttpStatusCode.NoContent, (await kura.Client.PostAsJsonAsync(
			$"/api/libraries/{library.Id}/tags/{tagIds["has_alias"]}/aliases",
			new AddAliasRequest("kept_alias"),
			KuraApp.Json)).StatusCode);
		Assert.Equal(HttpStatusCode.NoContent, (await kura.Client.PostAsJsonAsync(
			$"/api/libraries/{library.Id}/tags/{tagIds["implies_other"]}/parents",
			new AddImplicationRequest("implied_by_other"),
			KuraApp.Json)).StatusCode);
		await KuraApp.Succeeded<TagDetailsResponse>(await kura.Client.PatchAsJsonAsync(
			$"/api/libraries/{library.Id}/tags/{tagIds["has_description"]}",
			new ChangeTagRequest(null, null, "Keep me", null),
			KuraApp.Json));
		await KuraApp.Succeeded<List<PresetResponse>>(await kura.Client.PutAsJsonAsync(
			$"/api/libraries/{library.Id}/presets/1",
			new SetPresetRequest("on_preset"),
			KuraApp.Json));
		await KuraApp.Succeeded<List<BucketResponse>>(await kura.Client.PostAsJsonAsync(
			$"/api/libraries/{library.Id}/buckets",
			new AddBucketRequest("on_bucket"),
			KuraApp.Json));
		await KuraApp.Succeeded<AdditionResponse>(await kura.Client.PostAsJsonAsync(
			$"/api/libraries/{library.Id}/additions",
			new StartAdditionRequest(["on_addition"], false, false),
			KuraApp.Json));
		var importResponse = await kura.Client.PostAsJsonAsync(
			$"/api/libraries/{library.Id}/import",
			new ImportRequest(
				[],
				false,
				[],
				[new ImportFolderRequest("sub", new FolderGivesRequest([new TypedTagRequest("on_import", null)], [], false))],
				false),
			KuraApp.Json);
		Assert.Equal(HttpStatusCode.Accepted, importResponse.StatusCode);
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l.ImportedAt is not null && l.Importing is null, "import to finish");
		await KuraApp.Succeeded<ImageTagsResponse>(await kura.Client.DeleteAsync($"/api/libraries/{library.Id}/images/{c.Id}/tags/{tagIds["on_import"]}"));

		var undone = await Undo(kura, library.Id, a.Id, new UndoSuggestionsRequest(accepted.Given, accepted.Created));

		Assert.Empty(undone.Tags);
		Assert.Null(undone.Suggestions.Tags.Single(t => t.Name == "truly_unused").TagId);
		var remaining = await TagNames(kura, library.Id);
		Assert.DoesNotContain("truly_unused", remaining);
		foreach (string kept in new[]
		{
			"used_on_other",
			"has_alias",
			"implies_other",
			"implied_by_other",
			"has_description",
			"on_preset",
			"on_bucket",
			"on_addition",
			"on_import",
		})
		{
			Assert.Contains(kept, remaining);
			Assert.NotNull(undone.Suggestions.Tags.Single(t => t.Name == kept).TagId);
		}
	}

	[Fact]
	public async Task Undoing_ignores_missing_deleted_or_only_implied_tags_and_refuses_unknown_images()
	{
		await using var danbooru = await StandInDanbooru.StartAsync();
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start(services: danbooru.Use);
		var library = await kura.AddIndexed(LibraryFolder, 1);
		var image = (await kura.Images(library.Id)).Single();
		danbooru.Post(1, image.Md5, "", general: "child parent removed_earlier deleted_earlier");
		var child = await KuraApp.Succeeded<TagResponse>(await kura.Client.PostAsJsonAsync(
			$"/api/libraries/{library.Id}/tags",
			new CreateTagRequest("child", null),
			KuraApp.Json));
		Assert.Equal(HttpStatusCode.NoContent, (await kura.Client.PostAsJsonAsync(
			$"/api/libraries/{library.Id}/tags/{child.Id}/parents",
			new AddImplicationRequest("parent"),
			KuraApp.Json)).StatusCode);
		await kura.LookUp(library.Id);

		var suggestions = (await kura.Details(library.Id, image.Id)).Suggestions;
		var accepted = await Accept(kura, library.Id, image.Id, new AcceptSuggestionsRequest([.. suggestions.Tags.Select(t => t.Id)]));
		var tagIds = accepted.Tags.ToDictionary(t => t.Name, t => t.Id);

		await KuraApp.Succeeded<ImageTagsResponse>(await kura.Client.DeleteAsync($"/api/libraries/{library.Id}/images/{image.Id}/tags/{tagIds["removed_earlier"]}"));
		Assert.Equal(HttpStatusCode.NoContent, (await kura.Client.DeleteAsync($"/api/libraries/{library.Id}/tags/{tagIds["deleted_earlier"]}")).StatusCode);
		await KuraApp.Succeeded<ImageTagsResponse>(await kura.Client.DeleteAsync($"/api/libraries/{library.Id}/images/{image.Id}/tags/{tagIds["parent"]}"));

		var undone = await Undo(
			kura,
			library.Id,
			image.Id,
			new UndoSuggestionsRequest([tagIds["parent"], tagIds["removed_earlier"], tagIds["deleted_earlier"], 99999], [tagIds["removed_earlier"], tagIds["deleted_earlier"]]));

		Assert.Equal(["child", "parent"], undone.Tags.Select(t => t.Name));
		Assert.Null(undone.Tags.Single(t => t.Name == "parent").Source);
		Assert.DoesNotContain("removed_earlier", await TagNames(kura, library.Id));

		await KuraApp.Refused(await PostUndo(kura, library.Id, 99999, new UndoSuggestionsRequest([child.Id])), HttpStatusCode.NotFound);
		await KuraApp.Refused(await PostUndo(kura, library.Id, image.Id, new UndoSuggestionsRequest(Rating: (Rating)99)), HttpStatusCode.BadRequest);
	}

	[Fact]
	public async Task Turning_suggestions_off_refuses_lookups_and_searches_hides_suggestions_stops_automatic_lookups_and_keeps_them_for_when_turned_back_on()
	{
		await using var danbooru = await StandInDanbooru.StartAsync();
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start(services: danbooru.Use);
		var library = await kura.AddIndexed(LibraryFolder, 1);
		var a = (await kura.Images(library.Id)).Single();
		danbooru.Post(1, a.Md5, "s", general: "smile");
		await kura.LookUp(library.Id);
		var shown = (await kura.Details(library.Id, a.Id)).Suggestions;

		await kura.ChangeLibrary(
			library.Id,
			new ChangeLibraryRequest(null, LookUpFrom: LookUpFrom.All, LookUpAutomatically: true, SuggestExistingOnly: true));
		danbooru.StatusFor = _ => 503;
		TestMedia.Image(LibraryFolder, "b.png", 2);
		var b = (await kura.ImagesWhen(library.Id, images => images.Count == 2, "b.png")).Single(i => i.FileName == "b.png");
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l.LookUpError is not null, "automatic lookup to fail");
		danbooru.StatusFor = null;

		var off = await kura.ChangeLibrary(library.Id, new ChangeLibraryRequest(null, Suggestions: false));
		Assert.False(off.Suggestions);
		Assert.Null(off.LookUpError);
		Assert.Equal(LookUpFrom.All, off.LookUpFrom);
		Assert.True(off.LookUpAutomatically);
		Assert.True(off.SuggestExistingOnly);

		Assert.Contains(
			"suggestions are off",
			await KuraApp.Refused(await kura.Client.PostAsync($"/api/libraries/{library.Id}/suggestions/look-up", null), HttpStatusCode.BadRequest));
		Assert.Contains("suggestions are off", await kura.SearchRefused(library.Id, "suggestions"));
		Assert.Contains("suggestions are off", await kura.SearchRefused(library.Id, "-suggestions"));

		var hidden = (await kura.Details(library.Id, a.Id)).Suggestions;
		Assert.Equal((null, null), (hidden.PostId, hidden.Rating));
		Assert.Empty(hidden.Tags);
		var direct = await KuraApp.Succeeded<ImageSuggestionsResponse>(await kura.Client.GetAsync($"/api/libraries/{library.Id}/images/{a.Id}/suggestions"));
		Assert.Equal((null, null), (direct.PostId, direct.Rating));
		Assert.Empty(direct.Tags);

		int smile = Assert.Single(shown.Tags).Id;
		Assert.Contains(
			"suggestions are off",
			await KuraApp.Refused(await PostAccept(kura, library.Id, a.Id, new AcceptSuggestionsRequest([smile])), HttpStatusCode.BadRequest));
		Assert.Contains(
			"suggestions are off",
			await KuraApp.Refused(await PostDismiss(kura, library.Id, a.Id, new DismissSuggestionsRequest([smile])), HttpStatusCode.BadRequest));
		await Dismiss(kura, library.Id, a.Id, new DismissSuggestionsRequest([smile], Dismissed: false));

		int requestsBefore = danbooru.Requests;
		TestMedia.Image(LibraryFolder, "c.png", 3);
		var c = (await kura.ImagesWhen(library.Id, images => images.Count == 3, "c.png")).Single(i => i.FileName == "c.png");
		danbooru.Post(2, c.Md5, "g", general: "hat");
		TestMedia.Image(LibraryFolder, "d.png", 4);
		await kura.ImagesWhen(library.Id, images => images.Count == 4, "d.png, read in a pass after the one that read c.png ended");
		Assert.Equal(requestsBefore, danbooru.Requests);

		var on = await kura.ChangeLibrary(library.Id, new ChangeLibraryRequest(null, Suggestions: true, SuggestExistingOnly: false));
		Assert.True(on.Suggestions);
		Assert.Equal(LookUpFrom.All, on.LookUpFrom);
		Assert.True(on.LookUpAutomatically);
		Assert.Equal(["smile"], (await kura.Details(library.Id, a.Id)).Suggestions.Tags.Select(t => t.Name));
		await KuraApp.Eventually(
			() => kura.Library(library.Id),
			l => l.LookingUp is null && l.LastLookUp == new LastLookUpResponse(3, 1),
			"automatic lookup to resume after turning suggestions back on");
		Assert.Equal(requestsBefore + 1, danbooru.Requests);
		Assert.Contains(c.Md5, danbooru.Asked);
		Assert.Equal(["a.png", "c.png"], await kura.Found(library.Id, "suggestions"));
	}

	[Fact]
	public async Task Turning_suggestions_off_stops_a_lookup_waiting_to_ask_a_busy_danbooru_again_and_a_lookup_works_once_theyre_back_on()
	{
		await using var danbooru = await StandInDanbooru.StartAsync();
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start(services: danbooru.Use);
		var library = await kura.AddIndexed(LibraryFolder, 1);
		danbooru.StatusFor = _ => 503;
		danbooru.RetryAfter = TimeSpan.FromMinutes(2);
		await kura.PostLookUp(library.Id);
		await KuraApp.Eventually(() => Task.FromResult(danbooru.Requests), requests => requests == 1, "Danbooru to be asked");

		await kura.ChangeLibrary(library.Id, new ChangeLibraryRequest(null, Suggestions: false));
		var stopped = await KuraApp.Eventually(() => kura.Library(library.Id), l => l.LookingUp is null, "the lookup to stop");
		Assert.Null(stopped.LookUpError);
		Assert.Null(stopped.LastLookUp);

		danbooru.StatusFor = null;
		await kura.ChangeLibrary(library.Id, new ChangeLibraryRequest(null, Suggestions: true));
		Assert.Equal(new LastLookUpResponse(1, 0), await kura.LookUp(library.Id));
		Assert.Equal(2, danbooru.Requests);
	}

	private static Task<HttpResponseMessage> PostAccept(KuraApp kura, string libraryId, int imageId, AcceptSuggestionsRequest request) =>
		kura.Client.PostAsJsonAsync($"/api/libraries/{libraryId}/images/{imageId}/suggestions/accept", request, KuraApp.Json);

	private static async Task<AcceptedSuggestionsResponse> Accept(KuraApp kura, string libraryId, int imageId, AcceptSuggestionsRequest request) =>
		await KuraApp.Succeeded<AcceptedSuggestionsResponse>(await PostAccept(kura, libraryId, imageId, request));

	private static Task<HttpResponseMessage> PostUndo(KuraApp kura, string libraryId, int imageId, UndoSuggestionsRequest request) =>
		kura.Client.PostAsJsonAsync($"/api/libraries/{libraryId}/images/{imageId}/suggestions/undo", request, KuraApp.Json);

	private static async Task<UndoneSuggestionsResponse> Undo(KuraApp kura, string libraryId, int imageId, UndoSuggestionsRequest request) =>
		await KuraApp.Succeeded<UndoneSuggestionsResponse>(await PostUndo(kura, libraryId, imageId, request));

	private static async Task<List<string>> TagNames(KuraApp kura, string libraryId) =>
		[.. (await KuraApp.Succeeded<TagListResponse>(await kura.Client.GetAsync($"/api/libraries/{libraryId}/tags?limit=100"))).Tags.Select(t => t.Name)];

	private static async Task<ImageSuggestionsResponse> Dismiss(KuraApp kura, string libraryId, int imageId, DismissSuggestionsRequest request) =>
		await KuraApp.Succeeded<ImageSuggestionsResponse>(await PostDismiss(kura, libraryId, imageId, request));

	private static Task<HttpResponseMessage> PostDismiss(KuraApp kura, string libraryId, int imageId, DismissSuggestionsRequest request) =>
		kura.Client.PostAsJsonAsync($"/api/libraries/{libraryId}/images/{imageId}/suggestions/dismiss", request, KuraApp.Json);
}
