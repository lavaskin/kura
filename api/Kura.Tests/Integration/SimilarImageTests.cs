using System.Net;
using System.Net.Http.Json;
using Kura.Data;
using Kura.Models;
using Microsoft.EntityFrameworkCore;

namespace Kura.Tests.Integration;

public sealed class SimilarImageTests : LibraryFolderTest
{
	[Fact]
	public async Task The_same_picture_at_another_size_or_format_is_listed_as_similar_with_the_larger_suggested_and_pictures_with_no_detail_or_in_one_set_are_not()
	{
		TestMedia.Picture(LibraryFolder, "a.png", 1, 640, 480);
		TestMedia.Picture(LibraryFolder, "downloads/a small.jpg", 1, 320, 240);
		TestMedia.Picture(LibraryFolder, "b.png", 2);
		TestMedia.Picture(LibraryFolder, "c.png", 3);
		TestMedia.Picture(LibraryFolder, "c.webp", 3, 300, 220);
		TestMedia.Image(LibraryFolder, "red.png", 1);
		TestMedia.Image(LibraryFolder, "blue.png", 2, 128, 96);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 7);
		var ids = (await kura.Images(library.Id)).ToDictionary(i => i.FileName, i => i.Id);

		var similar = await KuraApp.Eventually(() => kura.Similar(library.Id), s => s.Count == 2, "the similar pictures paired");

		Assert.Equal(
			[["a.png", "a small.jpg"], ["c.png", "c.webp"]],
			similar.Select(s => s.Images.Select(i => i.FileName).ToList()).OrderBy(names => names[0], StringComparer.Ordinal));
		Assert.True(similar[0].Alike > similar[1].Alike, $"the most alike listed first, not {similar[0].Alike}% then {similar[1].Alike}%");
		Assert.All(similar, s => Assert.Equal(s.Images[0].Id, s.Suggested));
		Assert.All(similar, s => Assert.InRange(s.Alike, 90, 100));
		Assert.Equal(2, (await kura.Library(library.Id)).SimilarCount);
		Assert.Equal(["a small.jpg", "a.png"], (await kura.Images(library.Id, $"&q=similar:{ids["a.png"]}")).Select(i => i.FileName).Order(StringComparer.Ordinal));
		Assert.Equal(["b.png"], (await kura.Images(library.Id, $"&q=similar:{ids["b.png"]}")).Select(i => i.FileName));
		Assert.Equal(1, (await kura.Details(library.Id, ids["a small.jpg"])).SimilarCount);
		Assert.Equal(0, (await kura.Details(library.Id, ids["red.png"])).SimilarCount);
		Assert.Contains("similar:999", await SearchRefused(kura, library.Id, "similar:999"));
		Assert.Contains("similar:hu_tao", await SearchRefused(kura, library.Id, "similar:hu_tao"));

		await kura.MakeSet(library.Id, [ids["c.png"], ids["c.webp"]]);

		Assert.Equal(["a.png"], (await kura.Similar(library.Id)).Select(s => s.Images[0].FileName));
		Assert.Equal(1, (await kura.Library(library.Id)).SimilarCount);
		Assert.Equal(0, (await kura.Details(library.Id, ids["c.png"])).SimilarCount);

		int alike = (await kura.Similar(library.Id)).Single().Alike;
		Assert.True(alike < 100, "the smaller copy is less than 100% alike, to be left out by a stricter cut-off");
		var stricter = await KuraApp.Succeeded<LibraryResponse>(await ChangeAlike(kura, library.Id, alike + 1));

		Assert.Equal((alike + 1, 0), (stricter.SimilarAlike, stricter.SimilarCount));
		Assert.Equal(["a.png"], (await kura.Images(library.Id, $"&q=similar:{ids["a.png"]}")).Select(i => i.FileName));
		Assert.Equal(0, (await kura.Details(library.Id, ids["a.png"])).SimilarCount);
		Assert.Single(await kura.Similar(library.Id));
		Assert.Equal(1, (await KuraApp.Succeeded<LibraryResponse>(await ChangeAlike(kura, library.Id, alike))).SimilarCount);
		Assert.Contains("from 70 to 100", await KuraApp.Refused(await ChangeAlike(kura, library.Id, 69), HttpStatusCode.BadRequest));
	}

	private static Task<HttpResponseMessage> ChangeAlike(KuraApp kura, string libraryId, int alike) =>
		kura.Client.PatchAsJsonAsync($"/api/libraries/{libraryId}", new ChangeLibraryRequest(null, null, alike), KuraApp.Json);

	[Fact]
	public async Task Keeping_one_merges_the_others_tags_from_where_it_had_them_and_its_higher_rating_into_it_and_sends_the_others_files_to_the_trash_and_bringing_it_back_pairs_them_again()
	{
		TestMedia.Picture(LibraryFolder, "a.png", 1, 640, 480);
		string copy = TestMedia.Picture(LibraryFolder, "genshin/hutao/a.jpg", 1, 320, 240);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 2);
		await kura.Import(library.Id, new ImportRequest(null, null, null, null, Implications: false));
		var pair = (await KuraApp.Eventually(() => kura.Similar(library.Id), s => s.Count == 1, "the pair found")).Single();
		int keep = pair.Suggested;
		int delete = pair.Images[1].Id;
		await kura.Tag(library.Id, keep, "twin_tails");
		await kura.Tag(library.Id, delete, "character:raiden_shogun");
		await kura.Tag(library.Id, delete, "twin_tails");
		await KuraApp.Succeeded<ChangedImagesResponse>(await kura.ChangeImages(library.Id, new ChangeImagesRequest([keep], null, Rating.General)));
		await KuraApp.Succeeded<ChangedImagesResponse>(await kura.ChangeImages(library.Id, new ChangeImagesRequest([delete], null, Rating.Explicit)));
		await kura.SetSource(library.Id, delete, "https://example.com/other");

		var kept = await KuraApp.Succeeded<KeptSimilarResponse>(await kura.KeepSimilar(library.Id, keep, delete));

		Assert.Equal((keep, delete), (kept.Kept, kept.Deleted));
		var details = await kura.Details(library.Id, keep);
		Assert.Equal(
			[("genshin", TagSource.Folder), ("hutao", TagSource.Folder), ("raiden_shogun", TagSource.Hand), ("twin_tails", TagSource.Hand)],
			details.Tags.Select(t => (t.Name, t.Source!.Value)).OrderBy(t => t.Name, StringComparer.Ordinal));
		Assert.Equal(Rating.Explicit, details.Image.Rating);
		Assert.Equal("https://example.com/other", details.Source);
		Assert.Equal([keep], (await kura.Images(library.Id)).Select(i => i.Id));
		Assert.False(File.Exists(copy));
		Assert.Equal(["a.jpg"], Directory.GetFiles(Path.Combine(kura.TrashFolder, "files")).Select(Path.GetFileName));
		Assert.Empty(await kura.Similar(library.Id));
		Assert.Equal(0, (await kura.Library(library.Id)).SimilarCount);

		await kura.RestoreImages(library.Id, [delete]);

		Assert.Equal([delete], (await KuraApp.Eventually(() => kura.Similar(library.Id), s => s.Count == 1, "the pair found again")).Select(s => s.Images[1].Id));
		await KuraApp.Succeeded<ChangedImagesResponse>(await kura.ChangeImages(library.Id, new ChangeImagesRequest([delete], null, Rating.General)));
		await kura.SetSource(library.Id, delete, "https://example.com/ignored");
		await KuraApp.Succeeded<KeptSimilarResponse>(await kura.KeepSimilar(library.Id, keep, delete));
		var after = await kura.Details(library.Id, keep);
		Assert.Equal(Rating.Explicit, after.Image.Rating);
		Assert.Equal("https://example.com/other", after.Source);
		Assert.Contains("choose the image to keep", await KuraApp.Refused(await kura.KeepSimilar(library.Id, keep, null), HttpStatusCode.BadRequest));
		Assert.Contains("the same image", await KuraApp.Refused(await kura.KeepSimilar(library.Id, keep, keep), HttpStatusCode.BadRequest));
		Assert.Contains("the other image isn't", await KuraApp.Refused(await kura.KeepSimilar(library.Id, keep, 999), HttpStatusCode.NotFound));
		Assert.Contains("it isn't", await KuraApp.Refused(await kura.KeepSimilar(library.Id, 999, keep), HttpStatusCode.NotFound));
	}

	[Fact]
	public async Task Not_duplicates_hides_the_pair_for_good_even_after_one_is_deleted_and_brought_back_while_the_images_already_there_when_kura_upgrades_are_compared_once()
	{
		TestMedia.Picture(LibraryFolder, "a.png", 1, 640, 480);
		TestMedia.Picture(LibraryFolder, "a.jpg", 1, 320, 240);
		TestMedia.Picture(LibraryFolder, "b.png", 2, 640, 480);
		TestMedia.Picture(LibraryFolder, "b.jpg", 2, 320, 240);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 4);
		var pairs = await KuraApp.Eventually(() => kura.Similar(library.Id), s => s.Count == 2, "both pairs found");
		var dismissed = pairs.Single(p => p.Images[0].FileName == "a.png").Images.Select(i => i.Id).ToList();
		int other = pairs.Single(p => p.Images[0].FileName == "b.png").Images[1].Id;

		Assert.Equal(HttpStatusCode.NoContent, (await kura.NotDuplicates(library.Id, dismissed)).StatusCode);

		Assert.Equal(["b.png"], (await kura.Similar(library.Id)).Select(s => s.Images[0].FileName));
		Assert.Equal(1, (await kura.Library(library.Id)).SimilarCount);
		Assert.Contains("choose two images", await KuraApp.Refused(await kura.NotDuplicates(library.Id, [dismissed[0]]), HttpStatusCode.BadRequest));
		await KuraApp.Refused(await kura.NotDuplicates(library.Id, [dismissed[0], 999]), HttpStatusCode.NotFound);

		await kura.DeleteImages(library.Id, [dismissed[1], other]);
		Assert.Empty(await kura.Similar(library.Id));
		await kura.RestoreImages(library.Id, [dismissed[1], other]);

		Assert.Equal(["b.png"], (await KuraApp.Eventually(() => kura.Similar(library.Id), s => s.Count > 0, "the other pair found again")).Select(s => s.Images[0].FileName));

		await StopAsync(kura);
		await using (var db = LibraryDb.Open(Path.Combine(LibraryFolder, ".kura", "library.db")))
		{
			await db.SimilarPairs.ExecuteDeleteAsync();
			await db.Images.ExecuteUpdateAsync(set => set.SetProperty(i => i.PerceptualHash, (byte[]?)null).SetProperty(i => i.SimilarChecked, false));
		}

		kura = Start();
		await kura.Indexed(library.Id, 4);

		Assert.Equal(["b.png"], (await KuraApp.Eventually(() => kura.Similar(library.Id), s => s.Count == 1, "the pair found again")).Select(s => s.Images[0].FileName));
		Assert.Equal(1, (await kura.Library(library.Id)).SimilarCount);
	}

	private static async Task<string> SearchRefused(KuraApp kura, string libraryId, string search) =>
		await KuraApp.Refused(
			await kura.Client.GetAsync($"/api/libraries/{libraryId}/images?q={Uri.EscapeDataString(search)}"),
			HttpStatusCode.BadRequest);
}
