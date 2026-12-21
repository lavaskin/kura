using System.Net;
using System.Net.Http.Json;
using Kura.Data;
using Kura.Models;

namespace Kura.Tests.Integration;

public sealed class DuplicateTests : LibraryFolderTest
{
	private static readonly DateTime Earlier = DateTime.UtcNow.AddHours(-3);

	[Fact]
	public async Task An_image_with_more_than_one_file_is_listed_and_counted_suggesting_the_file_in_its_place_then_nearest_it_then_the_one_whose_folder_gives_it_the_most_tags_then_the_oldest()
	{
		string a = Modified(TestMedia.Image(LibraryFolder, "genshin/hutao/a.png", 1), Earlier.AddHours(2));
		Copy(a, "genshin/hutao/set/a.png", Earlier.AddHours(1));
		Copy(a, "genshin/a.png", Earlier);
		string b = Modified(TestMedia.Image(LibraryFolder, "genshin/b (1).png", 2), Earlier.AddHours(1));
		Copy(b, "genshin/b.png", Earlier);
		string c = Modified(TestMedia.Image(LibraryFolder, "genshin/hutao/c.png", 3), Earlier.AddHours(1));
		Copy(c, "zzz/c.png", Earlier);
		string d = Modified(TestMedia.Image(LibraryFolder, "genshin/raiden/d.png", 5), Earlier.AddHours(1));
		Copy(d, "wallpapers/d.png", Earlier);
		Modified(TestMedia.Image(LibraryFolder, "genshin/single.png", 4), Earlier);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 5);
		var wallpapers = new FolderGivesRequest([new TypedTagRequest("general:wallpaper", null)], [], false);
		await kura.Import(library.Id, new ImportRequest(null, null, null, [new ImportFolderRequest("wallpapers", wallpapers)], false));
		var raiden = await kura.FindTag(library.Id, "raiden");
		await KuraApp.Succeeded<TagDetailsResponse>(await kura.ChangeTag(library.Id, raiden.Id, new ChangeTagRequest("raiden_shogun", null, null, null)));

		var duplicates = await kura.Duplicates(library.Id);

		Assert.Equal(
			[
				["genshin/b.png", "genshin/b (1).png"],
				["genshin/hutao/a.png", "genshin/a.png", "genshin/hutao/set/a.png"],
				["genshin/hutao/c.png", "zzz/c.png"],
				["genshin/raiden/d.png", "wallpapers/d.png"],
			],
			duplicates.Select(d => d.Files.Select(f => f.Path).ToList()).OrderBy(paths => paths[0], StringComparer.Ordinal));
		Assert.All(duplicates, d => Assert.Equal(d.Files[0].Id, d.Suggested));
		Assert.Equal(duplicates.Select(d => d.Image.Id).OrderDescending(), duplicates.Select(d => d.Image.Id));
		Assert.Equal(4, (await kura.Library(library.Id)).DuplicateCount);
		Assert.Equal(duplicates.Select(d => d.Image.Id), (await kura.Images(library.Id, "&q=duplicates")).Select(i => i.Id));
		Assert.Equal(["single.png"], (await kura.Images(library.Id, "&q=-duplicates")).Select(i => i.FileName));
	}

	[Fact]
	public async Task Safe_mode_leaves_out_questionable_and_explicit_duplicates_saying_how_many_in_a_library_with_ratings_on()
	{
		string a = Modified(TestMedia.Image(LibraryFolder, "x/a.png", 1), Earlier);
		Copy(a, "y/a.png", Earlier);
		string b = Modified(TestMedia.Image(LibraryFolder, "x/b.png", 2), Earlier);
		Copy(b, "y/b.png", Earlier);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 2);
		int explicitImage = (await kura.Images(library.Id)).Single(i => i.FileName == "b.png").Id;
		Assert.Equal(HttpStatusCode.OK, (await kura.ChangeImages(library.Id, new ChangeImagesRequest([explicitImage], null, Rating.Explicit))).StatusCode);

		var safe = await kura.DuplicateList(library.Id, safe: true);
		var all = await kura.DuplicateList(library.Id, safe: false);
		Assert.Equal(HttpStatusCode.OK, (await kura.Client.PatchAsJsonAsync($"/api/libraries/{library.Id}", new ChangeLibraryRequest(false), KuraApp.Json)).StatusCode);
		var ratingsOff = await kura.DuplicateList(library.Id, safe: true);

		Assert.Equal(["a.png"], safe.Duplicates.Select(d => d.Image.FileName));
		Assert.Equal(1, safe.Hidden);
		Assert.Equal(["a.png", "b.png"], all.Duplicates.Select(d => d.Image.FileName).Order(StringComparer.Ordinal));
		Assert.Equal(0, all.Hidden);
		Assert.Equal((2, 0), (ratingsOff.Duplicates.Count, ratingsOff.Hidden));
	}

	[Fact]
	public async Task Keeping_one_file_sends_its_images_other_files_to_the_trash_and_keeping_all_stops_listing_it_until_another_file_comes_regression_keeping_one_after_keeping_all_hid_the_next_copy()
	{
		string a = Modified(TestMedia.Image(LibraryFolder, "x/a.png", 1), Earlier);
		Copy(a, "y/a.png", Earlier);
		string b = Modified(TestMedia.Image(LibraryFolder, "x/b.png", 2), Earlier);
		Copy(b, "y/b.png", Earlier);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 2);
		var duplicates = (await kura.Duplicates(library.Id)).ToDictionary(d => d.Image.FileName);
		var keep = duplicates["a.png"].Files.Single(f => f.Path == "x/a.png");
		var trash = duplicates["a.png"].Files.Single(f => f.Path == "y/a.png");

		var kept = await KuraApp.Succeeded<KeptFilesResponse>(await kura.Keep(library.Id, [keep.Id], [trash.Id]));

		Assert.Equal([trash.Id], kept.Trashed);
		Assert.Null(kept.Warning);
		Assert.True(File.Exists(a));
		Assert.False(File.Exists(Path.Combine(LibraryFolder, "y", "a.png")));
		Assert.Equal(["a.png"], Directory.GetFiles(Path.Combine(kura.TrashFolder, "files")).Select(Path.GetFileName));
		Assert.Equal(["x/a.png"], (await kura.Details(library.Id, duplicates["a.png"].Image.Id)).Files.Select(f => f.Path));
		Assert.Equal(["b.png"], (await kura.Duplicates(library.Id)).Select(d => d.Image.FileName));
		Assert.Equal((2, 1), await Counts(kura, library.Id));

		var keptAll = await kura.KeepAll(library.Id, [.. duplicates["b.png"].Files.Select(f => f.Id)]);

		Assert.Equal(HttpStatusCode.NoContent, keptAll.StatusCode);
		Assert.Empty(await kura.Duplicates(library.Id));
		Assert.Equal((2, 0), await Counts(kura, library.Id));
		Assert.True(File.Exists(b) && File.Exists(Path.Combine(LibraryFolder, "y", "b.png")));
		Assert.Equal(["b.png"], (await kura.Images(library.Id, "&q=duplicates")).Select(i => i.FileName));

		Copy(b, "z/b.png", Earlier);

		await KuraApp.Eventually(() => Counts(kura, library.Id), counts => counts == (2, 1), "the third file listed");
		var three = (await kura.Duplicates(library.Id)).Single().Files.ToDictionary(f => f.Path, f => f.Id);
		Assert.Equal(["x/b.png", "y/b.png", "z/b.png"], three.Keys.Order(StringComparer.Ordinal));

		await KuraApp.Succeeded<KeptFilesResponse>(await kura.Keep(library.Id, [three["x/b.png"]], [three["y/b.png"], three["z/b.png"]]));
		Copy(b, "w/b.png", Earlier);

		await KuraApp.Eventually(() => Counts(kura, library.Id), counts => counts == (2, 1), "the copy after keeping one listed");
		Assert.Equal(["w/b.png", "x/b.png"], (await kura.Duplicates(library.Id)).Single().Files.Select(f => f.Path).Order(StringComparer.Ordinal));

		Assert.Contains("choose some first", await KuraApp.Refused(await kura.Keep(library.Id, [], [trash.Id]), HttpStatusCode.BadRequest));
		Assert.Contains("choose some first", await KuraApp.Refused(await kura.Keep(library.Id, [keep.Id], null), HttpStatusCode.BadRequest));
		Assert.Contains("choose some first", await KuraApp.Refused(await kura.KeepAll(library.Id, null), HttpStatusCode.BadRequest));
		await KuraApp.Refused(await kura.Keep(library.Id, [999], [998]), HttpStatusCode.NotFound);
		await KuraApp.Refused(await kura.KeepAll(library.Id, [999]), HttpStatusCode.NotFound);
	}

	[Fact]
	public async Task A_file_that_comes_after_its_image_was_listed_is_neither_sent_to_the_trash_nor_kept_with_the_files_listed()
	{
		string a = Modified(TestMedia.Image(LibraryFolder, "x/a.png", 1), Earlier);
		Copy(a, "y/a.png", Earlier);
		string b = Modified(TestMedia.Image(LibraryFolder, "x/b.png", 2), Earlier);
		Copy(b, "y/b.png", Earlier);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 2);
		var listed = (await kura.Duplicates(library.Id)).ToDictionary(d => d.Image.FileName, d => d.Files.ToDictionary(f => f.Path, f => f.Id));
		string lateA = Copy(a, "z/a.png", Earlier);
		Copy(b, "z/b.png", Earlier);
		await KuraApp.Eventually(() => kura.Duplicates(library.Id), duplicates => duplicates.All(d => d.Files.Count == 3), "the late files listed");

		var kept = await KuraApp.Succeeded<KeptFilesResponse>(await kura.Keep(library.Id, [listed["a.png"]["x/a.png"]], [listed["a.png"]["y/a.png"]]));
		await kura.KeepAll(library.Id, [.. listed["b.png"].Values]);

		Assert.Equal([listed["a.png"]["y/a.png"]], kept.Trashed);
		Assert.True(File.Exists(lateA));
		var duplicates = (await kura.Duplicates(library.Id)).ToDictionary(d => d.Image.FileName, d => d.Files.Select(f => f.Path).Order(StringComparer.Ordinal).ToList());
		Assert.Equal(["x/a.png", "z/a.png"], duplicates["a.png"]);
		Assert.Equal(["x/b.png", "y/b.png", "z/b.png"], duplicates["b.png"]);
	}

	[Fact]
	public async Task Keeping_a_file_thats_gone_is_refused_leaving_the_images_other_files_where_they_are()
	{
		string a = Modified(TestMedia.Image(LibraryFolder, "x/a.png", 1), Earlier);
		string copy = Copy(a, "y/a.png", Earlier);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		var files = (await kura.Duplicates(library.Id)).Single().Files.ToDictionary(f => f.Path, f => f.Id);
		File.Delete(a);

		string refusal = await KuraApp.Refused(await kura.Keep(library.Id, [files["x/a.png"]], [files["y/a.png"]]), HttpStatusCode.Conflict);

		Assert.Equal("Couldn't keep x/a.png: it isn't there any more, so kura left its image's other files where they are.", refusal);
		Assert.True(File.Exists(copy));
		Assert.False(Directory.Exists(Path.Combine(kura.TrashFolder, "files")));
	}

	[Fact]
	public async Task Another_file_changed_since_kura_read_it_stays_where_it_is_while_the_rest_go_to_the_trash()
	{
		string a = Modified(TestMedia.Image(LibraryFolder, "x/a.png", 1), Earlier);
		Copy(a, "y/a.png", Earlier);
		Copy(a, "z/a.png", Earlier);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		var files = (await kura.Duplicates(library.Id)).Single().Files.ToDictionary(f => f.Path, f => f.Id);
		string changed = TestMedia.Image(LibraryFolder, "z/a.png", 2);

		var kept = await KuraApp.Succeeded<KeptFilesResponse>(await kura.Keep(library.Id, [files["x/a.png"]], [files["y/a.png"], files["z/a.png"]]));

		Assert.Equal([files["y/a.png"]], kept.Trashed);
		Assert.Equal("Couldn't delete z/a.png: it's changed since kura read it.", kept.Warning);
		Assert.True(File.Exists(changed));
		Assert.Equal(["a.png"], Directory.GetFiles(Path.Combine(kura.TrashFolder, "files")).Select(Path.GetFileName));
	}

	[Fact]
	public async Task Keeping_a_file_outside_its_images_place_moves_it_there_once_the_library_is_kept_sorted()
	{
		string a = TestMedia.Image(LibraryFolder, "genshin/hutao/a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		await kura.Import(library.Id, new ImportRequest(null, null, null, null, false));
		Assert.Equal(HttpStatusCode.Accepted, (await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy", null)).StatusCode);
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Tidying is null && l.KeepSorted, "the library tidied");
		Copy(a, "downloads/a.png", Earlier);
		var files = (await KuraApp.Eventually(() => kura.Duplicates(library.Id), d => d.Count == 1, "the copy listed")).Single().Files.ToDictionary(f => f.Path, f => f.Id);

		await KuraApp.Succeeded<KeptFilesResponse>(await kura.Keep(library.Id, [files["downloads/a.png"]], [files["genshin/hutao/a.png"]]));

		var image = (await kura.Images(library.Id)).Single().Id;
		await KuraApp.Eventually(
			async () => (await kura.Details(library.Id, image)).Files.Where(f => !f.Missing).Select(f => f.Path).ToList(),
			paths => paths.SequenceEqual(["genshin/hutao/a.png"]) && File.Exists(a),
			"the file kept moved into its place");
		Assert.False(File.Exists(Path.Combine(LibraryFolder, "downloads", "a.png")));
	}

	private static string Modified(string file, DateTime modified)
	{
		File.SetLastWriteTimeUtc(file, modified);
		return file;
	}

	private static async Task<(int Images, int Duplicates)> Counts(KuraApp kura, string libraryId)
	{
		var library = await kura.Library(libraryId);
		return (library.ImageCount, library.DuplicateCount);
	}

	private string Copy(string original, string relativePath, DateTime modified)
	{
		string copy = Path.Combine(LibraryFolder, relativePath);
		Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
		File.Copy(original, copy);
		return Modified(copy, modified);
	}
}
