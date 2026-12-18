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
		Assert.Equal(["minah"], (await kura.Tags(library.Id, "category=artist")).Tags.Select(t => t.Name));
		Assert.Equal(["hu_tao"], (await kura.Tags(library.Id, "search=UTA")).Tags.Select(t => t.Name));
		var longHair = await kura.FindTag(library.Id, "long_hair");
		Assert.Equal(["1.png", "2.png"], (await kura.Images(library.Id, $"&tag={longHair.Id}")).Select(i => i.FileName).Order());
		var page = await kura.Tags(library.Id, "offset=1&limit=1");
		Assert.Equal(["long_hair"], page.Tags.Select(t => t.Name));
		Assert.Equal(3, page.Total);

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
		await kura.Imply(library.Id, "hutao", "genshin_impact");
		await kura.Imply(library.Id, "hutao_(cosplay)", "hutao");

		Assert.Equal(
			"Couldn't rename hutao: there's already a tag called hu_tao.",
			await KuraApp.Refused(await kura.ChangeTag(library.Id, hutao, new ChangeTagRequest("hu_tao", null, null, null)), HttpStatusCode.Conflict));

		var merged = await KuraApp.Succeeded<TagDetailsResponse>(
			await kura.ChangeTag(library.Id, hutao, new ChangeTagRequest("hu_tao", null, null, Merge: true)));

		Assert.Equal((huTao, "hu_tao", TagCategory.Character, 3), (merged.Tag.Id, merged.Tag.Name, merged.Tag.Category, merged.Tag.Count));
		Assert.Equal(["hutao", "walnut"], merged.Aliases);
		Assert.Equal(["genshin_impact"], merged.Parents.Select(t => t.Name));
		Assert.Equal(["hutao_(cosplay)"], merged.Children.Select(t => t.Name));
		Assert.Equal(HttpStatusCode.NotFound, (await kura.Client.GetAsync($"/api/libraries/{library.Id}/tags/{hutao}")).StatusCode);
		Assert.Equal(
			[("hu_tao", (TagSource?)TagSource.Hand), ("genshin_impact", null)],
			(await kura.Details(library.Id, images["a.png"])).Tags.Select(t => (t.Name, t.Source)));
		Assert.Equal(huTao, (await kura.Tag(library.Id, images["b.png"], "walnut")).TagId);

		var renamed = await KuraApp.Succeeded<TagDetailsResponse>(
			await kura.ChangeTag(library.Id, huTao, new ChangeTagRequest(" Walnut ", TagCategory.Character, " The 77th director. ", null)));

		Assert.Equal(("walnut", "The 77th director."), (renamed.Tag.Name, renamed.Description));
		Assert.Equal(["hutao"], renamed.Aliases);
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
		await kura.Imply(library.Id, "hu_tao", "genshin_impact");
		await kura.Tag(library.Id, image, "smile");

		var deleted = await kura.Client.DeleteAsync($"/api/libraries/{library.Id}/tags/{huTao}");

		Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
		Assert.Equal(["smile"], (await kura.Details(library.Id, image)).Tags.Select(t => t.Name));
		Assert.Equal([("genshin_impact", 0), ("smile", 1)], (await kura.Tags(library.Id, "sort=name")).Tags.Select(t => (t.Name, t.Count)));
	}

	private static async Task<List<(string, string?)>> Completions(KuraApp kura, string libraryId, string typed) =>
	[
		.. (await kura.Client.GetFromJsonAsync<List<TagCompletionResponse>>(
				$"/api/libraries/{libraryId}/tags/autocomplete?q={Uri.EscapeDataString(typed)}",
				KuraApp.Json))!
			.Select(c => (c.Name, c.Alias)),
	];
}
