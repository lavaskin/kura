using System.Net;
using System.Net.Http.Json;
using Kura.Models;

namespace Kura.Tests.Integration;

public sealed class BucketTests : LibraryFolderTest
{
	[Fact]
	public async Task Buckets_are_up_to_nine_tags_in_the_order_added_whose_keys_close_up_when_one_goes_and_that_follow_their_tags_through_a_rename_a_merge_and_a_delete()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		int image = (await kura.Images(library.Id)).Single().Id;
		int hutao = (await kura.Tag(library.Id, image, "hutao")).TagId;
		int hair = (await kura.Tag(library.Id, image, "hair")).TagId;

		Assert.Empty(await Buckets(kura, library.Id));
		await Add(kura, library.Id, "character:Hu Tao");
		await Add(kura, library.Id, "hutao");
		var buckets = await Add(kura, library.Id, "long hair");

		Assert.Equal([(1, "hu_tao"), (2, "hutao"), (3, "long_hair")], Keys(buckets));
		Assert.Equal((await kura.CategoryIds(library.Id))["character"], buckets[0].Tag.CategoryId);
		Assert.Equal((hutao, 1), (buckets[1].Tag.Id, buckets[1].Tag.Count));
		Assert.Contains("long_hair is on 3 already", await KuraApp.Refused(await Post(kura, library.Id, "long_hair"), HttpStatusCode.Conflict));
		Assert.Contains("start with -", await KuraApp.Refused(await Post(kura, library.Id, "-hair"), HttpStatusCode.BadRequest));

		Assert.Equal([(1, "hu_tao"), (2, "long_hair")], Keys(await Remove(kura, library.Id, hutao)));
		Assert.Equal([(1, "hu_tao"), (2, "long_hair")], Keys(await Remove(kura, library.Id, hutao)));
		Assert.Equal([(1, "hu_tao"), (2, "long_hair")], Keys(await Remove(kura, library.Id, hair)));
		await Add(kura, library.Id, "hutao");
		Assert.Equal([(1, "hu_tao"), (2, "long_hair"), (3, "hutao")], Keys(await Buckets(kura, library.Id)));

		await KuraApp.Succeeded<TagDetailsResponse>(await kura.ChangeTag(library.Id, hutao, new ChangeTagRequest("hu_tao", null, null, Merge: true)));
		int longHair = (await kura.FindTag(library.Id, "long_hair")).Id;
		await KuraApp.Succeeded<TagDetailsResponse>(await kura.ChangeTag(library.Id, longHair, new ChangeTagRequest("hair", null, null, Merge: true)));

		Assert.Equal([(1, "hu_tao"), (2, "hair")], Keys(await Buckets(kura, library.Id)));
		Assert.Equal(hair, (await Buckets(kura, library.Id))[1].Tag.Id);

		await KuraApp.Succeeded<TagDetailsResponse>(await kura.ChangeTag(library.Id, hair, new ChangeTagRequest("short_hair", null, null, null)));
		Assert.Equal([(1, "hu_tao"), (2, "short_hair")], Keys(await Buckets(kura, library.Id)));

		int huTao = (await kura.FindTag(library.Id, "hu_tao")).Id;
		Assert.Equal(HttpStatusCode.NoContent, (await kura.Client.DeleteAsync($"/api/libraries/{library.Id}/tags/{huTao}")).StatusCode);
		Assert.Equal([(1, "short_hair")], Keys(await Buckets(kura, library.Id)));

		foreach (string name in new[] { "a", "b", "c", "d", "e", "f", "g", "h" })
		{
			await Add(kura, library.Id, name);
		}

		Assert.Equal(9, (await Buckets(kura, library.Id)).Count);
		Assert.Contains("9 already", await KuraApp.Refused(await Post(kura, library.Id, "i"), HttpStatusCode.Conflict));
		Assert.Equal(HttpStatusCode.NotFound, (await kura.Client.GetAsync($"/api/libraries/{library.Id}/tags/find?name=i")).StatusCode);
	}

	[Fact]
	public async Task Taking_two_buckets_off_in_a_row_takes_off_the_two_chosen_rather_than_the_one_that_moved_onto_the_second_ones_key()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		foreach (string name in new[] { "a", "b", "c" })
		{
			await Add(kura, library.Id, name);
		}

		var buckets = await Add(kura, library.Id, "d");
		await Remove(kura, library.Id, buckets[1].Tag.Id);

		Assert.Equal([(1, "a"), (2, "d")], Keys(await Remove(kura, library.Id, buckets[2].Tag.Id)));
	}

	private static List<(int Key, string Name)> Keys(IEnumerable<BucketResponse> buckets) => [.. buckets.Select(b => (b.Key, b.Tag.Name))];

	private static async Task<List<BucketResponse>> Buckets(KuraApp kura, string libraryId) =>
		(await kura.Client.GetFromJsonAsync<List<BucketResponse>>($"/api/libraries/{libraryId}/buckets", KuraApp.Json))!;

	private static Task<HttpResponseMessage> Post(KuraApp kura, string libraryId, string name) =>
		kura.Client.PostAsJsonAsync($"/api/libraries/{libraryId}/buckets", new AddBucketRequest(name), KuraApp.Json);

	private static async Task<List<BucketResponse>> Add(KuraApp kura, string libraryId, string name) =>
		await KuraApp.Succeeded<List<BucketResponse>>(await Post(kura, libraryId, name));

	private static async Task<List<BucketResponse>> Remove(KuraApp kura, string libraryId, int tagId) =>
		await KuraApp.Succeeded<List<BucketResponse>>(await kura.Client.DeleteAsync($"/api/libraries/{libraryId}/buckets/{tagId}"));
}
