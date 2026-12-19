using System.Net;
using System.Net.Http.Json;
using Kura.Models;

namespace Kura.Tests.Integration;

public sealed class PresetTests : LibraryFolderTest
{
	[Fact]
	public async Task Presets_put_one_tag_on_each_key_from_1_to_9_and_follow_it_through_a_rename_a_merge_and_a_delete()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		int image = (await kura.Images(library.Id)).Single().Id;
		int hutao = (await kura.Tag(library.Id, image, "hutao")).TagId;
		int hair = (await kura.Tag(library.Id, image, "hair")).TagId;

		Assert.Empty(await Presets(kura, library.Id));
		await Set(kura, library.Id, 1, "character:Hu Tao");
		await Set(kura, library.Id, 2, "hutao");
		var presets = await Set(kura, library.Id, 3, "long hair");

		Assert.Equal([(1, "hu_tao"), (2, "hutao"), (3, "long_hair")], Keys(presets));
		Assert.Equal((await kura.CategoryIds(library.Id))["character"], presets[0].Tag.CategoryId);
		Assert.Equal((hutao, 1), (presets[1].Tag.Id, presets[1].Tag.Count));

		Assert.Equal([(1, "hu_tao"), (2, "hutao"), (9, "long_hair")], Keys(await Set(kura, library.Id, 9, "long_hair")));
		Assert.Equal([(1, "hu_tao"), (2, "hutao"), (9, "long_hair")], Keys(await Presets(kura, library.Id)));
		Assert.Contains("keys 1 to 9", await KuraApp.Refused(await Put(kura, library.Id, 10, "hair"), HttpStatusCode.BadRequest));
		Assert.Contains("keys 1 to 9", await KuraApp.Refused(await Put(kura, library.Id, 0, "hair"), HttpStatusCode.BadRequest));
		Assert.Contains("start with -", await KuraApp.Refused(await Put(kura, library.Id, 4, "-hair"), HttpStatusCode.BadRequest));

		await KuraApp.Succeeded<TagDetailsResponse>(await kura.ChangeTag(library.Id, hutao, new ChangeTagRequest("hu_tao", null, null, Merge: true)));
		int longHair = (await kura.FindTag(library.Id, "long_hair")).Id;
		await KuraApp.Succeeded<TagDetailsResponse>(await kura.ChangeTag(library.Id, longHair, new ChangeTagRequest("hair", null, null, Merge: true)));

		Assert.Equal([(1, "hu_tao"), (9, "hair")], Keys(await Presets(kura, library.Id)));
		Assert.Equal(hair, (await Presets(kura, library.Id))[1].Tag.Id);

		await KuraApp.Succeeded<TagDetailsResponse>(await kura.ChangeTag(library.Id, hair, new ChangeTagRequest("short_hair", null, null, null)));

		Assert.Equal([(1, "hu_tao"), (9, "short_hair")], Keys(await Presets(kura, library.Id)));

		Assert.Equal([(9, "short_hair")], Keys(await KuraApp.Succeeded<List<PresetResponse>>(await kura.Client.DeleteAsync($"/api/libraries/{library.Id}/presets/1"))));
		Assert.Equal(HttpStatusCode.NoContent, (await kura.Client.DeleteAsync($"/api/libraries/{library.Id}/tags/{hair}")).StatusCode);

		Assert.Empty(await Presets(kura, library.Id));
	}

	private static List<(int Key, string Name)> Keys(IEnumerable<PresetResponse> presets) => [.. presets.Select(p => (p.Key, p.Tag.Name))];

	private static async Task<List<PresetResponse>> Presets(KuraApp kura, string libraryId) =>
		(await kura.Client.GetFromJsonAsync<List<PresetResponse>>($"/api/libraries/{libraryId}/presets", KuraApp.Json))!;

	private static Task<HttpResponseMessage> Put(KuraApp kura, string libraryId, int key, string name) =>
		kura.Client.PutAsJsonAsync($"/api/libraries/{libraryId}/presets/{key}", new SetPresetRequest(name), KuraApp.Json);

	private static async Task<List<PresetResponse>> Set(KuraApp kura, string libraryId, int key, string name) =>
		await KuraApp.Succeeded<List<PresetResponse>>(await Put(kura, libraryId, key, name));
}
