using System.Net;
using System.Net.Http.Json;
using Kura.Data;
using Kura.Models;

namespace Kura.Tests.Integration;

public sealed class SearchTests : LibraryFolderTest
{
	[Fact]
	public async Task A_tag_finds_its_images_by_name_or_alias_and_where_its_implied_and_terms_exclude_either_or_and_match_wildcards()
	{
		var tagged = new Dictionary<string, string[]>
		{
			["a.png"] = ["character:hu_tao", "long_hair"],
			["b.png"] = ["character:raiden_shogun", "long_hair", "swimsuit"],
			["c.png"] = ["character:yae_miko", "short_hair"],
			["d.png"] = ["hu_tao", "swimsuit"],
			["e.png"] = [],
		};
		foreach (var (file, i) in tagged.Keys.Select((file, i) => (file, i)))
		{
			TestMedia.Image(LibraryFolder, file, i + 1, 100 + (i * 10), 100);
		}

		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, tagged.Count);
		var images = (await kura.Images(library.Id)).ToDictionary(i => i.FileName, i => i.Id);
		foreach (var (file, names) in tagged)
		{
			foreach (string name in names)
			{
				await kura.Tag(library.Id, images[file], name);
			}
		}

		var huTao = await kura.FindTag(library.Id, "hu_tao");
		await kura.Imply(library.Id, huTao.Id, "series:genshin_impact");
		await kura.Imply(library.Id, (await kura.FindTag(library.Id, "raiden_shogun")).Id, "genshin_impact");
		var aliased = await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/tags/{huTao.Id}/aliases", new AddAliasRequest("hutao"), KuraApp.Json);
		Assert.Equal(HttpStatusCode.NoContent, aliased.StatusCode);

		Assert.Equal(["a.png", "d.png"], await Found(kura, library.Id, "hu_tao"));
		Assert.Equal(["a.png", "d.png"], await Found(kura, library.Id, "HuTao"));
		Assert.Equal(["a.png", "b.png"], await Found(kura, library.Id, "\"long hair\""));
		Assert.Equal(["a.png", "d.png"], await Found(kura, library.Id, "character:hu_tao"));
		Assert.Equal(["a.png", "d.png"], await Found(kura, library.Id, "\"character: hu tao\""));
		Assert.Equal(["a.png", "d.png"], await Found(kura, library.Id, "\"character : hu tao\""));
		Assert.Equal(["a.png", "d.png"], await Found(kura, library.Id, "\"character: hu*\""));
		Assert.Equal(["b.png", "c.png", "e.png"], await Found(kura, library.Id, "-\"character: hu*\""));
		Assert.Equal(["a.png", "b.png", "d.png"], await Found(kura, library.Id, "genshin_impact"));
		Assert.Equal(["a.png"], await Found(kura, library.Id, "genshin_impact -swimsuit"));
		Assert.Equal(["b.png", "c.png"], await Found(kura, library.Id, "~raiden_shogun ~yae_miko"));
		Assert.Equal(["b.png"], await Found(kura, library.Id, "~raiden_shogun ~yae_miko long_hair"));
		Assert.Equal(["a.png", "b.png"], await Found(kura, library.Id, "long_*"));
		Assert.Equal(["a.png", "b.png", "c.png"], await Found(kura, library.Id, "*_hair"));
		Assert.Equal(["a.png", "d.png"], await Found(kura, library.Id, "hut*"));
		Assert.Equal(["a.png", "b.png", "c.png", "d.png"], await Found(kura, library.Id, "character:*"));
		Assert.Equal(["a.png", "b.png", "c.png", "d.png"], await Found(kura, library.Id, "*"));
		Assert.Equal(["e.png"], await Found(kura, library.Id, "-character:*"));
		Assert.Equal(["e.png"], await Found(kura, library.Id, "-*"));

		Assert.Contains("hu_taoo", await Refused(kura, library.Id, "hu_tao hu_taoo"));
		Assert.Contains("nothing_*", await Refused(kura, library.Id, "-nothing_*"));
		Assert.Contains("meta:*", await Refused(kura, library.Id, "meta:*"));

		var details = await kura.Details(library.Id, images["b.png"], $"sort=resolution&q={Uri.EscapeDataString("genshin_impact")}");
		Assert.Equal(("d.png", "a.png"), (details.Previous?.FileName, details.Next?.FileName));
	}

	[Fact]
	public async Task Ratings_status_types_sizes_tag_counts_and_folders_filter_the_images_and_an_order_replaces_the_sort()
	{
		TestMedia.Image(LibraryFolder, "big.png", 1, 300, 200);
		TestMedia.Image(LibraryFolder, "Blue Archive/asuna/small.png", 2, 50, 50);
		TestMedia.Image(LibraryFolder, "other/square.png", 3, 100, 100);
		TestMedia.AnimatedGif(LibraryFolder, "moving.gif");
		TestMedia.Video(LibraryFolder, "clip.mp4", 1, 80, 60);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 5);
		var all = (await kura.Images(library.Id)).ToDictionary(i => i.FileName);
		await Change(kura, library.Id, new ChangeImagesRequest([all["big.png"].Id], Archived: null, Rating.Explicit));
		await Change(kura, library.Id, new ChangeImagesRequest([all["small.png"].Id], Archived: null, Rating.General));
		await Change(kura, library.Id, new ChangeImagesRequest([all["square.png"].Id], Archived: null, Rating.Questionable));
		await Change(kura, library.Id, new ChangeImagesRequest([all["moving.gif"].Id], Archived: null, Rating.Sensitive));
		await Change(kura, library.Id, new ChangeImagesRequest([all["clip.mp4"].Id], Archived: true, Rating: null));
		await kura.Tag(library.Id, all["big.png"].Id, "sky");
		await kura.Tag(library.Id, all["big.png"].Id, "cloud");
		await kura.Tag(library.Id, all["small.png"].Id, "asuna");

		Assert.Equal(["big.png"], await Found(kura, library.Id, "rating:e"));
		Assert.Equal(["big.png", "small.png"], await Found(kura, library.Id, "rating:g,explicit"));
		Assert.Equal(["moving.gif"], await Found(kura, library.Id, "rating:s"));
		Assert.Equal(["clip.mp4"], await Found(kura, library.Id, "rating:none"));
		Assert.Equal(["clip.mp4"], await Found(kura, library.Id, "rating:unrated"));
		Assert.Equal(["big.png", "clip.mp4"], await Found(kura, library.Id, "~rating:e ~type:video"));
		Assert.Equal(["clip.mp4", "moving.gif", "small.png"], await Found(kura, library.Id, "-rating:e -rating:q"));
		Assert.Equal(["clip.mp4"], await Found(kura, library.Id, "archived"));
		Assert.Equal(["clip.mp4"], await Found(kura, library.Id, "-inbox"));
		Assert.Equal(["big.png", "moving.gif", "small.png", "square.png"], await Found(kura, library.Id, "inbox"));
		Assert.Equal(["clip.mp4", "moving.gif"], await Found(kura, library.Id, "type:video,animation"));
		Assert.Equal(["big.png", "small.png", "square.png"], await Found(kura, library.Id, "type:picture"));
		Assert.Equal(["big.png"], await Found(kura, library.Id, "width:>=300"));
		Assert.Equal(["small.png", "square.png"], await Found(kura, library.Id, "width:50..100 height:<=100 type:image"));
		var largest = all.Values.MaxBy(i => i.Size)!;
		Assert.Equal([largest.FileName], await Found(kura, library.Id, $"size:>={largest.Size}"));
		Assert.Equal(4, (await Found(kura, library.Id, $"size:<{largest.Size} size:<1gb")).Count);
		Assert.Equal(["big.png"], await Found(kura, library.Id, "tagcount:>=2"));
		Assert.Equal(["big.png", "small.png"], await Found(kura, library.Id, "-tagcount:0"));
		Assert.Equal(["small.png"], await Found(kura, library.Id, "folder:\"blue archive\""));
		Assert.Equal(["small.png"], await Found(kura, library.Id, "folder:\"Blue Archive/asuna/\""));
		Assert.Equal(["big.png", "clip.mp4", "moving.gif", "small.png"], await Found(kura, library.Id, "-folder:other"));
		Assert.Contains("folder:\"blue arch\"", await Refused(kura, library.Id, "-folder:\"blue arch\""));
		Assert.Contains("rating:x", await Refused(kura, library.Id, "rating:x"));

		var byTags = await kura.Images(library.Id, "&sort=oldest&q=order:tagcount");
		Assert.Equal([("big.png", 2), ("small.png", 1)], byTags.Take(2).Select(i => (i.FileName, i.TagCount)));
		Assert.Equal(byTags.Skip(2).Select(i => i.Id).OrderDescending(), byTags.Skip(2).Select(i => i.Id));
		Assert.Equal(5, byTags.Count);
		Assert.Equal(
			(await kura.Images(library.Id, "&sort=resolution")).Select(i => i.FileName),
			(await kura.Images(library.Id, "&sort=oldest&q=order:resolution")).Select(i => i.FileName));
		Assert.Equal(
			(await kura.Images(library.Id, "&sort=random&seed=7")).Select(i => i.FileName),
			(await kura.Images(library.Id, "&seed=7&q=order:random")).Select(i => i.FileName));

		var safe = await kura.Images(library.Id, "&safe=true");
		Assert.Equal(["moving.gif", "small.png"], Names(safe));
		Assert.Empty(await kura.Images(library.Id, "&safe=true&q=rating:e"));
		Assert.Empty(await kura.Images(library.Id, "&safe=true&q=-rating:g,s"));
		var unsafeNeighbours = await kura.Details(library.Id, all["moving.gif"].Id, "sort=resolution");
		Assert.Equal(("clip.mp4", "small.png"), (unsafeNeighbours.Previous?.FileName, unsafeNeighbours.Next?.FileName));
		var safeNeighbours = await kura.Details(library.Id, all["moving.gif"].Id, "sort=resolution&safe=true");
		Assert.Equal((null, "small.png"), (safeNeighbours.Previous?.FileName, safeNeighbours.Next?.FileName));
		Assert.Equal(all["big.png"].Id, (await kura.Details(library.Id, all["big.png"].Id, "safe=true")).Image.Id);
		Assert.Equal(all["clip.mp4"].Id, (await kura.Details(library.Id, all["clip.mp4"].Id, "safe=true")).Image.Id);
		int sky = (await kura.FindTag(library.Id, "sky")).Id;
		Assert.Equal(["big.png"], Names(await kura.Images(library.Id, $"&tag={sky}")));
		Assert.Empty(await kura.Images(library.Id, $"&tag={sky}&safe=true"));
		var ratingsOff = await kura.Client.PatchAsJsonAsync($"/api/libraries/{library.Id}", new ChangeLibraryRequest(false), KuraApp.Json);
		Assert.Equal(HttpStatusCode.OK, ratingsOff.StatusCode);
		Assert.Equal(5, (await kura.Images(library.Id, "&safe=true")).Count);
		Assert.Contains("rating:e", await Refused(kura, library.Id, "-rating:e"));
	}

	[Fact]
	public async Task A_folder_matches_in_any_case_beyond_ascii_and_a_tag_term_naming_nothing_is_refused_naming_it_as_typed_regression_folders_ignored_case_only_in_ascii_and_a_missing_tag_was_named_without_its_prefix()
	{
		TestMedia.Image(LibraryFolder, "Ébauches/Hu Tao/a.png", 1);
		TestMedia.Image(LibraryFolder, "other/b.png", 2);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 2);

		Assert.Equal(["a.png"], await Found(kura, library.Id, "folder:ébauches"));
		Assert.Equal(["a.png"], await Found(kura, library.Id, "folder:\"ÉBAUCHES/hu tao\""));
		Assert.Equal(["b.png"], await Found(kura, library.Id, "-folder:éBAUCHES"));
		Assert.Contains("character:Hu_Taoo", await Refused(kura, library.Id, "-character:Hu_Taoo"));
		Assert.Contains("character:", await Refused(kura, library.Id, "character:"));
	}

	[Fact]
	public async Task A_file_name_matches_part_of_any_of_its_images_files_on_disk_or_the_whole_name_with_a_wildcard_in_any_case_and_never_a_folder()
	{
		TestMedia.Image(LibraryFolder, "genshin/Hu Tao 01.png", 1);
		TestMedia.Image(LibraryFolder, "Été 100%.jpg", 2);
		TestMedia.Image(LibraryFolder, "img_0002.webp", 3);
		TestMedia.Image(LibraryFolder, "imgx0003.png", 4);
		TestMedia.Image(LibraryFolder, "1000.png.webp", 5);
		string original = TestMedia.Image(LibraryFolder, "original.png", 6);
		File.Copy(original, Path.Combine(LibraryFolder, "copy.png"));
		string gone = Path.Combine(LibraryFolder, "gone.png");
		File.Copy(original, gone);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 6);
		int copied = (await kura.ImagesWhen(library.Id, images => images.Any(i => i.FileCount == 3), "the image's three files")).Single(i => i.FileCount == 3).Id;

		Assert.Equal(["Hu Tao 01.png"], await Found(kura, library.Id, "file:\"hu tao\""));
		Assert.Equal(["Hu Tao 01.png"], await Found(kura, library.Id, "file:TAO"));
		Assert.Equal(["Été 100%.jpg"], await Found(kura, library.Id, "file:été"));
		Assert.Equal(["Été 100%.jpg"], await Found(kura, library.Id, "file:100%"));
		Assert.Equal(["img_0002.webp"], await Found(kura, library.Id, "file:img_"));
		Assert.Equal(["1000.png.webp", "img_0002.webp"], await Found(kura, library.Id, "file:*.webp"));
		Assert.Equal(["Hu Tao 01.png", "imgx0003.png"], await Found(kura, library.Id, "file:*.png -file:original"));
		Assert.Equal(["img_0002.webp", "imgx0003.png"], await Found(kura, library.Id, "file:img*"));
		Assert.Equal(["Hu Tao 01.png", "img_0002.webp", "imgx0003.png"], await Found(kura, library.Id, "~file:img* ~file:*01*"));
		Assert.Empty(await Found(kura, library.Id, "file:genshin"));
		Assert.Empty(await Found(kura, library.Id, "file:nothing_like_it"));
		Assert.Equal([copied], await FoundIds(kura, library.Id, "file:copy"));
		Assert.Equal([copied], await FoundIds(kura, library.Id, "file:gone"));

		File.Delete(gone);
		await kura.ImagesWhen(library.Id, images => images.Single(i => i.Id == copied).FileCount == 2, "the deleted file to be missing");

		Assert.Empty(await Found(kura, library.Id, "file:gone"));
		Assert.Equal([copied], await FoundIds(kura, library.Id, "file:original"));
		Assert.DoesNotContain(copied, await FoundIds(kura, library.Id, "-file:copy"));
	}

	private static async Task<List<string>> Found(KuraApp kura, string libraryId, string search) =>
		Names(await kura.Images(libraryId, $"&q={Uri.EscapeDataString(search)}"));

	private static async Task<List<int>> FoundIds(KuraApp kura, string libraryId, string search) =>
		[.. (await kura.Images(libraryId, $"&q={Uri.EscapeDataString(search)}")).Select(i => i.Id)];

	private static async Task<string> Refused(KuraApp kura, string libraryId, string search) =>
		await KuraApp.Refused(
			await kura.Client.GetAsync($"/api/libraries/{libraryId}/images?q={Uri.EscapeDataString(search)}"),
			HttpStatusCode.BadRequest);

	private static async Task Change(KuraApp kura, string libraryId, ChangeImagesRequest change)
	{
		var response = await kura.ChangeImages(libraryId, change);
		Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
	}

	private static List<string> Names(List<ImageResponse> images) => [.. images.Select(i => i.FileName).Order(StringComparer.Ordinal)];
}
