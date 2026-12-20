using System.Net;
using System.Net.Http.Json;
using Kura.Data;
using Kura.Models;

namespace Kura.Tests.Integration;

public sealed class RestoringTests : LibraryFolderTest
{
	[Fact]
	public async Task A_deleted_image_brought_back_has_its_files_back_where_they_were_with_its_id_tags_rating_and_thumbnail()
	{
		string original = TestMedia.Image(LibraryFolder, "genshin/hu tao.png", 1);
		string copy = Path.Combine(LibraryFolder, "copies", "hu tao.png");
		Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
		File.Copy(original, copy);
		TestMedia.Image(LibraryFolder, "kept.png", 2);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 2);
		var huTao = (await kura.Images(library.Id)).Single(i => i.FileName == "hu tao.png");
		var tagged = await kura.Tag(library.Id, huTao.Id, "character:hu_tao");
		await kura.Tag(library.Id, huTao.Id, "long_hair");
		await kura.Imply(library.Id, tagged.TagId, "series:genshin_impact");
		Assert.Equal(HttpStatusCode.NoContent, (await kura.ChangeImages(library.Id, new ChangeImagesRequest([huTao.Id], true, Rating.Explicit))).StatusCode);
		var before = await kura.Details(library.Id, huTao.Id);
		await Delete(kura, library.Id, huTao.Id);

		var restored = await KuraApp.Succeeded<RestoreImagesResponse>(await Restore(kura, library.Id, huTao.Id));

		Assert.Null(restored.Warning);
		var after = await kura.Details(library.Id, huTao.Id);
		Assert.Equal(before.Image, after.Image);
		Assert.Equal(before.Files.Select(f => f.Path), after.Files.Select(f => f.Path));
		Assert.Equal(TagsOf(before), TagsOf(after));
		Assert.Equal(
			[("genshin_impact", (TagSource?)null, "hu_tao"), ("hu_tao", TagSource.Hand, ""), ("long_hair", TagSource.Hand, "")],
			TagsOf(after));
		Assert.True(File.Exists(original));
		Assert.True(File.Exists(copy));
		Assert.Empty(Directory.GetFiles(Path.Combine(kura.TrashFolder, "files")));
		Assert.Empty(Directory.GetFiles(Path.Combine(kura.TrashFolder, "info")));
		Assert.Equal(HttpStatusCode.OK, (await kura.Client.GetAsync($"/api/libraries/{library.Id}/thumbnails/{huTao.Sha256}")).StatusCode);
		Assert.Equal(2, (await kura.Library(library.Id)).ImageCount);
		Assert.Contains("trash", await KuraApp.Refused(await Restore(kura, library.Id, huTao.Id), HttpStatusCode.NotFound));

		await StopAsync(kura);
		kura = Start();
		await kura.Indexed(library.Id, 2);

		var restarted = await kura.Details(library.Id, huTao.Id);
		Assert.Equal(after.Image, restarted.Image);
		Assert.Equal(TagsOf(after), TagsOf(restarted));
	}

	[Fact]
	public async Task An_image_comes_back_only_while_its_file_is_in_the_trash_and_nothing_has_taken_its_place()
	{
		string solo = TestMedia.Image(LibraryFolder, "solo.png", 1);
		byte[] bytes = await File.ReadAllBytesAsync(solo);
		TestMedia.Image(LibraryFolder, "other.png", 2);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 2);
		int id = (await kura.Images(library.Id)).Single(i => i.FileName == "solo.png").Id;
		await Delete(kura, library.Id, id);
		TestMedia.Image(LibraryFolder, "solo.png", 3);
		await kura.ImagesWhen(library.Id, images => images.Count == 2, "the new solo.png indexed");

		Assert.Contains("there's a file at solo.png already", await KuraApp.Refused(await Restore(kura, library.Id, id), HttpStatusCode.Conflict));

		File.Delete(solo);
		await kura.ImagesWhen(library.Id, images => images.Count == 1, "the new solo.png gone");

		Assert.Null((await KuraApp.Succeeded<RestoreImagesResponse>(await Restore(kura, library.Id, id))).Warning);
		Assert.Equal(bytes, await File.ReadAllBytesAsync(solo));
		Assert.Equal(["other.png", "solo.png"], (await kura.Images(library.Id)).Select(i => i.FileName).Order());
		Assert.Equal(id, (await kura.Images(library.Id)).Single(i => i.FileName == "solo.png").Id);

		await Delete(kura, library.Id, id);
		File.Delete(Path.Combine(kura.TrashFolder, "files", "solo.png"));

		Assert.Contains("solo.png isn't in the trash any more", await KuraApp.Refused(await Restore(kura, library.Id, id), HttpStatusCode.Conflict));
		Assert.Equal(["other.png"], (await kura.Images(library.Id)).Select(i => i.FileName));

		await File.WriteAllBytesAsync(Path.Combine(LibraryFolder, "solo again.png"), bytes);
		await kura.ImagesWhen(library.Id, images => images.Count == 2, "solo again.png indexed");

		Assert.Contains("same contents", await KuraApp.Refused(await Restore(kura, library.Id, id), HttpStatusCode.Conflict));
		Assert.Contains("same contents", await KuraApp.Refused(await Restore(kura, library.Id, id), HttpStatusCode.Conflict));
	}

	[Fact]
	public async Task An_image_comes_back_with_the_files_that_can_and_says_which_stayed_behind()
	{
		string original = TestMedia.Image(LibraryFolder, "hu tao.png", 1);
		string copy = Path.Combine(LibraryFolder, "copies", "hu tao.png");
		Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
		File.Copy(original, copy);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		int id = (await kura.Images(library.Id)).Single().Id;
		await Delete(kura, library.Id, id);
		TestMedia.Image(LibraryFolder, "copies/hu tao.png", 2);
		await kura.ImagesWhen(library.Id, images => images.Count == 1, "the other copies/hu tao.png indexed");

		var restored = await KuraApp.Succeeded<RestoreImagesResponse>(await Restore(kura, library.Id, id));

		Assert.Equal("Brought the image back without copies/hu tao.png: there's a file at copies/hu tao.png already.", restored.Warning);
		Assert.Equal(["hu tao.png"], (await kura.Details(library.Id, id)).Files.Select(f => f.Path));
		Assert.Equal(2, (await kura.Images(library.Id)).Count);
		Assert.Single(Directory.GetFiles(Path.Combine(kura.TrashFolder, "files")));
	}

	private static List<(string Name, TagSource? Source, string ImpliedBy)> TagsOf(ImageDetailsResponse details) =>
		[.. details.Tags.Select(t => (t.Name, t.Source, string.Join(",", t.ImpliedBy)))];

	private static async Task Delete(KuraApp kura, string libraryId, int imageId)
	{
		var deleted = await kura.Client.PostAsJsonAsync($"/api/libraries/{libraryId}/images/delete", new DeleteImagesRequest([imageId]));
		Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
	}

	private static Task<HttpResponseMessage> Restore(KuraApp kura, string libraryId, int imageId) =>
		kura.Client.PostAsJsonAsync($"/api/libraries/{libraryId}/images/restore", new RestoreImagesRequest([imageId]));
}
