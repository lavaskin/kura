using System.Net;
using System.Net.Http.Json;
using Kura.Data;
using Kura.Models;

namespace Kura.Tests.Integration;

public sealed class TagTests : LibraryFolderTest
{
	[Fact]
	public async Task Tags_are_listed_and_completed_with_how_many_images_on_disk_have_them()
	{
		string gone = TestMedia.Image(LibraryFolder, "1.png", 1);
		TestMedia.Image(LibraryFolder, "2.png", 2);
		TestMedia.Image(LibraryFolder, "3.png", 3);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 3);
		var images = (await kura.Images(library.Id)).ToDictionary(i => i.FileName, i => i.Id);
		foreach (int image in images.Values)
		{
			await kura.Tag(library.Id, image, "character:hu_tao");
		}

		await kura.Tag(library.Id, images["1.png"], "long_hair");
		await kura.Tag(library.Id, images["2.png"], "long_hair");
		await kura.Tag(library.Id, images["3.png"], "artist:minah");
		var huTao = await kura.FindTag(library.Id, "hu_tao");
		await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/tags/{huTao.Id}/aliases", new AddAliasRequest("hutao"), KuraApp.Json);

		Assert.Equal(
			[("hu_tao", 3), ("long_hair", 2), ("minah", 1)],
			(await kura.Tags(library.Id)).Tags.Select(t => (t.Name, t.Count)));
		Assert.Equal(["hu_tao", "long_hair", "minah"], (await kura.Tags(library.Id, "sort=name")).Tags.Select(t => t.Name));
		var categories = await kura.CategoryIds(library.Id);
		Assert.Equal(["minah"], (await kura.Tags(library.Id, $"category={categories["artist"]}")).Tags.Select(t => t.Name));
		Assert.Equal(
			["hu_tao", "minah"],
			(await kura.Tags(library.Id, $"category={categories["artist"]}&category={categories["character"]}&sort=name")).Tags.Select(t => t.Name));
		Assert.Equal(["hu_tao"], (await kura.Tags(library.Id, "search=UTA")).Tags.Select(t => t.Name));
		var longHair = await kura.FindTag(library.Id, "long_hair");
		Assert.Equal(["1.png", "2.png"], (await kura.Images(library.Id, $"&tag={longHair.Id}")).Select(i => i.FileName).Order());
		var page = await kura.Tags(library.Id, "offset=1&limit=1");
		Assert.Equal(["long_hair"], page.Tags.Select(t => t.Name));
		Assert.Equal(3, page.Total);

		foreach (string unused in new[] { "zebra", "artist:apple" })
		{
			var made = await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/tags", new CreateTagRequest(unused, null), KuraApp.Json);
			Assert.True(made.IsSuccessStatusCode);
		}

		Assert.Equal(
			[("apple", 0), ("zebra", 0), ("minah", 1), ("long_hair", 2), ("hu_tao", 3)],
			(await kura.Tags(library.Id, "sort=least")).Tags.Select(t => (t.Name, t.Count)));
		Assert.Equal(["apple", "minah"], (await kura.Tags(library.Id, $"sort=least&category={categories["artist"]}")).Tags.Select(t => t.Name));
		Assert.Equal(["zebra", "minah", "long_hair", "hu_tao"], (await kura.Tags(library.Id, "sort=least&search=a&offset=1")).Tags.Select(t => t.Name));
		var leastPage = await kura.Tags(library.Id, "sort=least&offset=1&limit=2");
		Assert.Equal(["zebra", "minah"], leastPage.Tags.Select(t => t.Name));
		Assert.Equal(5, leastPage.Total);

		Assert.Equal(
			[("hu_tao", (string?)null)],
			await Completions(kura, library.Id, "hu"));
		Assert.Equal([("hu_tao", "hutao")], await Completions(kura, library.Id, "hut"));
		Assert.Equal([("long_hair", null)], await Completions(kura, library.Id, "hair"));
		Assert.Equal([("minah", null)], await Completions(kura, library.Id, "artist:mi"));
		Assert.Equal(huTao.Id, (await kura.FindTag(library.Id, "HuTao")).Id);
		Assert.Equal(
			HttpStatusCode.NotFound,
			(await kura.Client.GetAsync($"/api/libraries/{library.Id}/tags/find?name=nobody")).StatusCode);

		File.Delete(gone);

		await KuraApp.Eventually(
			() => kura.FindTag(library.Id, "hu_tao"),
			tag => tag.Count == 2,
			"hu_tao counted on the images still on disk");
		Assert.Equal(1, (await kura.FindTag(library.Id, "long_hair")).Count);
	}

	[Fact]
	public async Task Renaming_a_tag_onto_another_merges_them_when_asked_to()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		TestMedia.Image(LibraryFolder, "b.png", 2);
		TestMedia.Image(LibraryFolder, "c.png", 3);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 3);
		var images = (await kura.Images(library.Id)).ToDictionary(i => i.FileName, i => i.Id);
		int hutao = (await kura.Tag(library.Id, images["a.png"], "hutao")).TagId;
		await kura.Tag(library.Id, images["c.png"], "hutao");
		int huTao = (await kura.Tag(library.Id, images["b.png"], "character:hu_tao")).TagId;
		await kura.Tag(library.Id, images["c.png"], "hu_tao");
		await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/tags/{hutao}/aliases", new AddAliasRequest("walnut"), KuraApp.Json);
		await kura.Imply(library.Id, hutao, "genshin_impact");
		Assert.Equal(HttpStatusCode.NoContent, (await kura.AddChild(library.Id, hutao, "hutao_(cosplay)")).StatusCode);

		Assert.Equal(
			"Couldn't rename hutao: there's already a tag called hu_tao.",
			await KuraApp.Refused(await kura.ChangeTag(library.Id, hutao, new ChangeTagRequest("hu_tao", null, null, null)), HttpStatusCode.Conflict));

		var merged = await KuraApp.Succeeded<TagDetailsResponse>(
			await kura.ChangeTag(library.Id, hutao, new ChangeTagRequest("hu_tao", null, null, Merge: true)));

		int character = (await kura.CategoryIds(library.Id))["character"];
		Assert.Equal((huTao, "hu_tao", character, 3), (merged.Tag.Id, merged.Tag.Name, merged.Tag.CategoryId, merged.Tag.Count));
		Assert.Equal(["hutao", "walnut"], merged.Aliases);
		Assert.Equal(["genshin_impact"], merged.Parents.Select(t => t.Name));
		Assert.Equal(["hutao_(cosplay)"], merged.Children.Select(t => t.Name));
		Assert.Equal(HttpStatusCode.NotFound, (await kura.Client.GetAsync($"/api/libraries/{library.Id}/tags/{hutao}")).StatusCode);
		Assert.Equal(
			[("hu_tao", (TagSource?)TagSource.Hand), ("genshin_impact", null)],
			(await kura.Details(library.Id, images["a.png"])).Tags.Select(t => (t.Name, t.Source)));
		Assert.Equal(huTao, (await kura.Tag(library.Id, images["b.png"], "walnut")).TagId);

		var renamed = await KuraApp.Succeeded<TagDetailsResponse>(
			await kura.ChangeTag(library.Id, huTao, new ChangeTagRequest(" Walnut ", character, " The 77th director. ", null)));

		Assert.Equal(("walnut", "The 77th director."), (renamed.Tag.Name, renamed.Description));
		Assert.Equal(["hutao"], renamed.Aliases);
	}

	[Fact]
	public async Task A_merge_that_would_make_a_loop_is_refused_naming_it_until_the_path_between_them_goes()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		int huTao = (await kura.Tag(library.Id, (await kura.Images(library.Id)).Single().Id, "hu_tao")).TagId;
		await kura.Imply(library.Id, huTao, "genshin_impact");
		int genshinImpact = (await kura.FindTag(library.Id, "genshin_impact")).Id;
		await kura.Imply(library.Id, genshinImpact, "mihoyo");
		int mihoyo = (await kura.FindTag(library.Id, "mihoyo")).Id;
		var merge = new ChangeTagRequest("hu_tao", null, null, Merge: true);

		Assert.Equal(
			"Couldn't merge mihoyo into hu_tao: hu_tao → genshin_impact → hu_tao would make a loop.",
			await KuraApp.Refused(await kura.ChangeTag(library.Id, mihoyo, merge), HttpStatusCode.Conflict));
		Assert.Equal(["mihoyo"], (await kura.TagDetails(library.Id, genshinImpact)).Parents.Select(t => t.Name));

		var unimplied = await kura.Client.DeleteAsync($"/api/libraries/{library.Id}/tags/{mihoyo}/children/{genshinImpact}");

		Assert.Equal(HttpStatusCode.NoContent, unimplied.StatusCode);
		var merged = await KuraApp.Succeeded<TagDetailsResponse>(await kura.ChangeTag(library.Id, mihoyo, merge));
		Assert.Equal(huTao, merged.Tag.Id);
		Assert.Equal(["mihoyo"], merged.Aliases);
	}

	[Fact]
	public async Task An_alias_finds_its_tag_by_name_and_in_the_list_until_it_is_removed()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		int huTao = (await kura.Tag(library.Id, (await kura.Images(library.Id)).Single().Id, "hu_tao")).TagId;
		string aliases = $"/api/libraries/{library.Id}/tags/{huTao}/aliases";
		await kura.Client.PostAsJsonAsync(aliases, new AddAliasRequest("walnut"), KuraApp.Json);

		Assert.Equal(["hu_tao"], (await kura.Tags(library.Id, "search=waln")).Tags.Select(t => t.Name));
		Assert.Equal(huTao, (await kura.FindTag(library.Id, "walnut")).Id);

		var removed = await kura.Client.DeleteAsync($"{aliases}?name=Walnut");

		Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
		Assert.Empty((await kura.TagDetails(library.Id, huTao)).Aliases);
		Assert.Empty((await kura.Tags(library.Id, "search=waln")).Tags);
		Assert.Equal(
			HttpStatusCode.NotFound,
			(await kura.Client.GetAsync($"/api/libraries/{library.Id}/tags/find?name=walnut")).StatusCode);
	}

	[Fact]
	public async Task Making_a_tag_puts_it_in_the_category_chosen_or_typed_or_else_the_default_and_refuses_a_name_already_taken()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		string tags = $"/api/libraries/{library.Id}/tags";
		var categories = await kura.CategoryIds(library.Id);

		var made = await KuraApp.Succeeded<TagResponse>(
			await kura.Client.PostAsJsonAsync(tags, new CreateTagRequest("Raiden Shogun", categories["character"]), KuraApp.Json));
		var typed = await KuraApp.Succeeded<TagResponse>(
			await kura.Client.PostAsJsonAsync(tags, new CreateTagRequest("series:genshin_impact", categories["general"]), KuraApp.Json));
		var unchosen = await KuraApp.Succeeded<TagResponse>(
			await kura.Client.PostAsJsonAsync(tags, new CreateTagRequest("smile", null), KuraApp.Json));
		await kura.Client.PostAsJsonAsync($"{tags}/{made.Id}/aliases", new AddAliasRequest("ei"), KuraApp.Json);

		Assert.Equal(("raiden_shogun", categories["character"], 0), (made.Name, made.CategoryId, made.Count));
		Assert.Equal(("genshin_impact", categories["series"]), (typed.Name, typed.CategoryId));
		Assert.Equal(categories["general"], unchosen.CategoryId);
		Assert.Equal(
			"Couldn't make the tag: there's no such category in this library.",
			await KuraApp.Refused(await kura.Client.PostAsJsonAsync(tags, new CreateTagRequest("ganyu", 99), KuraApp.Json), HttpStatusCode.BadRequest));
		Assert.Equal(made.Id, (await kura.Tag(library.Id, (await kura.Images(library.Id)).Single().Id, "raiden_shogun")).TagId);
		Assert.Equal(
			"Couldn't make the tag: there's already a tag called raiden_shogun.",
			await KuraApp.Refused(await kura.Client.PostAsJsonAsync(tags, new CreateTagRequest("raiden_shogun", null), KuraApp.Json), HttpStatusCode.Conflict));
		Assert.Equal(
			"Couldn't make the tag: ei is an alias of raiden_shogun.",
			await KuraApp.Refused(await kura.Client.PostAsJsonAsync(tags, new CreateTagRequest("ei", null), KuraApp.Json), HttpStatusCode.Conflict));
		Assert.Contains(
			"start with ~",
			await KuraApp.Refused(await kura.Client.PostAsJsonAsync(tags, new CreateTagRequest("~ei", null), KuraApp.Json), HttpStatusCode.BadRequest));
	}

	[Fact]
	public async Task Deleting_a_tag_takes_it_and_what_it_implied_off_its_images()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		int image = (await kura.Images(library.Id)).Single().Id;
		int huTao = (await kura.Tag(library.Id, image, "hu_tao")).TagId;
		await kura.Imply(library.Id, huTao, "genshin_impact");
		await kura.Tag(library.Id, image, "smile");

		Assert.Equal(
			"Couldn't delete hu_tao: an image has it now.",
			await KuraApp.Refused(await kura.Client.DeleteAsync($"/api/libraries/{library.Id}/tags/{huTao}?unused=true"), HttpStatusCode.Conflict));
		Assert.Equal(["genshin_impact", "hu_tao", "smile"], (await kura.Details(library.Id, image)).Tags.Select(t => t.Name).Order());

		var deleted = await kura.Client.DeleteAsync($"/api/libraries/{library.Id}/tags/{huTao}");

		Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
		Assert.Equal(["smile"], (await kura.Details(library.Id, image)).Tags.Select(t => t.Name));
		Assert.Equal([("genshin_impact", 0), ("smile", 1)], (await kura.Tags(library.Id, "sort=name")).Tags.Select(t => (t.Name, t.Count)));
		int genshinImpact = (await kura.FindTag(library.Id, "genshin_impact")).Id;
		Assert.Equal(
			HttpStatusCode.NoContent,
			(await kura.Client.DeleteAsync($"/api/libraries/{library.Id}/tags/{genshinImpact}?unused=true")).StatusCode);
		Assert.Equal(["smile"], (await kura.Tags(library.Id)).Tags.Select(t => t.Name));
	}

	[Fact]
	public async Task A_tags_parent_and_child_suggestions_leave_out_the_tag_what_it_is_linked_to_and_what_would_make_a_loop()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		string tags = $"/api/libraries/{library.Id}/tags";
		int porche = (await KuraApp.Succeeded<TagResponse>(
			await kura.Client.PostAsJsonAsync(tags, new CreateTagRequest("porche", null), KuraApp.Json))).Id;
		await kura.Imply(library.Id, porche, "porche_ag");
		await kura.Imply(library.Id, (await kura.FindTag(library.Id, "porche_ag")).Id, "porche_group");
		foreach (var (parent, child) in new[] { ("porche", "porche_911"), ("porche_911", "porche_911_gt3"), ("porche", "taycan") })
		{
			var added = await kura.AddChild(library.Id, (await kura.FindTag(library.Id, parent)).Id, child);
			Assert.Equal(HttpStatusCode.NoContent, added.StatusCode);
		}

		int taycan = (await kura.FindTag(library.Id, "taycan")).Id;
		await kura.Client.PostAsJsonAsync($"{tags}/{taycan}/aliases", new AddAliasRequest("porche_taycan"), KuraApp.Json);
		string[] portraits = [.. Enumerable.Range(1, 10).Select(n => $"portrait_{n:00}")];
		foreach (string portrait in portraits)
		{
			await kura.Client.PostAsJsonAsync(tags, new CreateTagRequest(portrait, null), KuraApp.Json);
		}

		Assert.Equal(
			["porche_group", .. portraits[..9]],
			(await Completions(kura, library.Id, "por", $"&parentOf={porche}")).Select(c => c.Item1));
		Assert.Equal(
			["porche_911_gt3", .. portraits[..9]],
			(await Completions(kura, library.Id, "por", $"&childOf={porche}")).Select(c => c.Item1));
		Assert.Equal([("taycan", "porche_taycan")], await Completions(kura, library.Id, "porche_t"));
		Assert.Empty(await Completions(kura, library.Id, "porche_t", $"&parentOf={porche}"));
		Assert.Empty(await Completions(kura, library.Id, "porche_t", $"&childOf={porche}"));
	}

	[Fact]
	public async Task Suggestions_leave_out_the_tags_excepted_and_their_aliases_and_still_show_ten()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		string tags = $"/api/libraries/{library.Id}/tags";
		string[] others = [.. Enumerable.Range(1, 10).Select(n => $"hu_{n:00}")];
		var ids = new Dictionary<string, int>();
		foreach (string name in others)
		{
			ids[name] = (await KuraApp.Succeeded<TagResponse>(
				await kura.Client.PostAsJsonAsync(tags, new CreateTagRequest(name, null), KuraApp.Json))).Id;
		}

		int huTao = (await kura.Tag(library.Id, (await kura.Images(library.Id)).Single().Id, "hu_tao")).TagId;
		await kura.Client.PostAsJsonAsync($"{tags}/{huTao}/aliases", new AddAliasRequest("hutao"), KuraApp.Json);
		await kura.AddChild(library.Id, ids["hu_02"], "hu_01");

		Assert.Equal(["hu_tao", .. others[..9]], (await Completions(kura, library.Id, "hu")).Select(c => c.Item1));
		Assert.Equal([.. others], (await Completions(kura, library.Id, "hu", $"&except={huTao}")).Select(c => c.Item1));
		Assert.Equal([("hu_tao", "hutao")], await Completions(kura, library.Id, "hut"));
		Assert.Empty(await Completions(kura, library.Id, "hut", $"&except={huTao}"));
		Assert.Equal(
			[.. others[1..]],
			(await Completions(kura, library.Id, "hu", $"&except={huTao}&except={ids["hu_01"]}")).Select(c => c.Item1));
		Assert.Equal(
			[.. others[2..]],
			(await Completions(kura, library.Id, "hu", $"&except={huTao}&parentOf={ids["hu_01"]}")).Select(c => c.Item1));
		Assert.Equal(
			[.. others],
			(await Completions(kura, library.Id, "hu", $"&except={huTao}&except=9999")).Select(c => c.Item1));
	}

	[Fact]
	public async Task Autocomplete_returns_ten_distinct_tags_even_when_early_tags_have_many_matching_aliases_regression_aliases_filled_the_limit_before_deduplicating()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		string tags = $"/api/libraries/{library.Id}/tags";
		int first = (await kura.Tag(library.Id, (await kura.Images(library.Id)).Single().Id, "alpha_01")).TagId;
		for (int i = 1; i <= 25; i++)
		{
			Assert.Equal(
				HttpStatusCode.NoContent,
				(await kura.Client.PostAsJsonAsync($"{tags}/{first}/aliases", new AddAliasRequest($"alpha_01_a{i:00}"), KuraApp.Json)).StatusCode);
		}

		for (int i = 2; i <= 12; i++)
		{
			await KuraApp.Succeeded<TagResponse>(await kura.Client.PostAsJsonAsync(tags, new CreateTagRequest($"alpha_{i:00}", null), KuraApp.Json));
		}

		var completed = await Completions(kura, library.Id, "alpha");

		Assert.Equal(10, completed.Count);
		Assert.Equal(
			Enumerable.Range(1, 10).Select(i => $"alpha_{i:00}"),
			completed.Select(c => c.Item1));
	}

	private static async Task<List<(string, string?)>> Completions(KuraApp kura, string libraryId, string typed, string also = "") =>
	[
		.. (await kura.Client.GetFromJsonAsync<List<TagCompletionResponse>>(
				$"/api/libraries/{libraryId}/tags/autocomplete?q={Uri.EscapeDataString(typed)}{also}",
				KuraApp.Json))!
			.Select(c => (c.Name, c.Alias)),
	];
}
