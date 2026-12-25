using System.Net;
using System.Net.Http.Json;
using Kura.Models;

namespace Kura.Tests.Integration;

public sealed class TidyRulesTests : LibraryFolderTest
{
	private static readonly string[] RenamingFiles = ["horses/a.png", "horses/agnes tachyon/tachyon.png", "horses/b.png", "hatsune miku/one.png", "hatsune miku/two.png"];

	[Fact]
	public async Task A_library_cant_be_tidied_until_its_folders_are_imported_regression_a_tidy_before_the_import_let_the_import_move_every_image()
	{
		TestMedia.Image(LibraryFolder, "genshin/hutao/_lewd/hutao.png", 1);
		var kura = Start();
		var library = await kura.AddIndexed(LibraryFolder, 1);

		Assert.Null((await kura.Library(library.Id)).ImportedAt);
		Assert.Contains("haven't been imported", await KuraApp.Refused(await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy", null), HttpStatusCode.Conflict));

		await kura.Import(library.Id, new ImportRequest(null, null, null, null, false));
		await StopAsync(kura);
		var again = Start();
		await again.Indexed(library.Id, 1);

		Assert.NotNull((await again.Library(library.Id)).ImportedAt);
		await again.Tidy(library.Id);
		Assert.True(File.Exists(Path.Combine(LibraryFolder, "genshin/hutao/hutao.png")));
	}

	[Fact]
	public async Task Keep_sorted_can_be_turned_on_only_once_the_library_is_tidied()
	{
		TestMedia.Image(LibraryFolder, "genshin/hutao/hutao.png", 1);
		var kura = Start();
		var library = await kura.AddIndexed(LibraryFolder, 1);

		Assert.Contains("tidy it first", await KuraApp.Refused(await kura.PatchLibrary(library.Id, new ChangeLibraryRequest(null, KeepSorted: true)), HttpStatusCode.Conflict));

		await kura.Import(library.Id, new ImportRequest(null, null, null, null, false));
		await kura.Tidy(library.Id);
		var off = await kura.ChangeLibrary(library.Id, new ChangeLibraryRequest(null, KeepSorted: false));
		var on = await kura.ChangeLibrary(library.Id, new ChangeLibraryRequest(null, KeepSorted: true));

		Assert.Equal((false, true), (off.KeepSorted, on.KeepSorted));
		Assert.Contains(
			"nothing to put back",
			await KuraApp.Refused(await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy/undo", null), HttpStatusCode.NotFound));
	}

	[Fact]
	public async Task A_librarys_folder_levels_follow_its_imports_and_deleting_one_stops_keeping_it_sorted_and_with_none_it_cant_be_tidied()
	{
		TestMedia.Image(LibraryFolder, "genshin/hutao/hutao.png", 1);
		var kura = Start();
		var library = await kura.AddIndexed(LibraryFolder, 1);
		var categories = await kura.CategoryIds(library.Id);

		var nested = await kura.Import(library.Id, new ImportRequest(null, null, null, null, false));
		var apart = await kura.Import(library.Id, new ImportRequest(null, Nested: false, null, null, false));
		await kura.Tidy(library.Id);
		await KuraApp.Succeeded<IReadOnlyList<CategoryResponse>>(await kura.Client.DeleteAsync($"/api/libraries/{library.Id}/categories/{categories["series"]}"));
		var deleted = await kura.Library(library.Id);
		var levelless = await kura.Import(library.Id, new ImportRequest([], null, null, null, false));

		Assert.Equal([categories["series"], categories["character"]], nested.Levels);
		Assert.Equal([categories["series"]], apart.Levels);
		Assert.False(deleted.KeepSorted);
		Assert.Equal([categories["character"]], deleted.Levels);
		Assert.Empty(levelless.Levels);
		Assert.Contains("no folder levels", await KuraApp.Refused(await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy", null), HttpStatusCode.Conflict));
	}

	[Fact]
	public async Task A_folder_not_named_after_its_tag_or_an_alias_is_listed_as_renamed_after_the_tag_unless_its_name_is_kept_as_an_alias()
	{
		var (kura, library) = await RenamingAsync();
		var summary = await kura.TidySummary(library.Id);
		int umamusume = (await kura.FindTag(library.Id, "umamusume")).Id;

		Assert.Equal(
			[
				new TidyRenameResponse(umamusume, "horses", "umamusume", 3, "horses", null),
				new TidyRenameResponse(
					(await kura.FindTag(library.Id, "vocaloid")).Id,
					"hatsune miku",
					"vocaloid",
					2,
					"hatsune_miku",
					"Can't be kept: there's already a tag called hatsune_miku."),
			],
			summary.Plan.Renames);

		await AddAliasAsync(kura, library.Id, umamusume, "horses");
		var kept = await kura.TidySummary(library.Id);

		Assert.Equal(["hatsune miku"], kept.Plan.Renames.Select(rename => rename.From));
		Assert.Equal((2, false), (kept.Plan.Files, kept.Plan.FlattensRatings));

		await kura.Tidy(library.Id);

		Assert.Equal(
			["horses/a.png", "horses/agnes tachyon/tachyon.png", "horses/b.png", "vocaloid/hatsune miku/one.png", "vocaloid/hatsune miku/two.png"],
			OnDisk());
	}

	[Fact]
	public async Task Renaming_a_tag_or_removing_the_alias_its_folder_is_named_after_moves_its_images_once_the_library_is_kept_sorted()
	{
		var (kura, library) = await RenamingAsync();
		int umamusume = (await kura.FindTag(library.Id, "umamusume")).Id;
		await AddAliasAsync(kura, library.Id, umamusume, "horses");
		await kura.Tidy(library.Id);
		int tachyon = (await kura.FindTag(library.Id, "agnes_tachyon")).Id;

		var renamed = await kura.Client.PatchAsJsonAsync($"/api/libraries/{library.Id}/tags/{tachyon}", new ChangeTagRequest("tachyon", null, null, null), KuraApp.Json);
		Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);

		await MovedAsync(kura, library.Id, "horses/tachyon/tachyon.png");

		var removed = await kura.Client.DeleteAsync($"/api/libraries/{library.Id}/tags/{umamusume}/aliases?name=horses");
		Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);

		await MovedAsync(kura, library.Id, "umamusume/tachyon/tachyon.png");
		await MovedAsync(kura, library.Id, "umamusume/a.png");
	}

	[Fact]
	public async Task A_series_implying_another_places_its_images_in_its_own_folder_regression_ff7s_images_went_to_unsorted_with_final_fantasy()
	{
		string[] files = ["ff7/cloud.png", "ff7/tifa lockhart/tifa.png", "ff14/yshtola.png", "ff7/crossover.png"];
		MakeImages(files);

		var kura = Start();
		var library = await kura.AddIndexed(LibraryFolder, files.Length);
		await kura.Import(library.Id, new ImportRequest(null, null, null, null, true));
		await kura.Imply(library.Id, (await kura.FindTag(library.Id, "ff7")).Id, "series:final_fantasy");
		await kura.Imply(library.Id, (await kura.FindTag(library.Id, "ff14")).Id, "series:final_fantasy");
		await kura.Tag(library.Id, (await kura.Images(library.Id)).Single(i => i.FileName == "crossover.png").Id, "series:ff14");

		await kura.Tidy(library.Id);

		Assert.Equal(["ff14/yshtola.png", "ff7/cloud.png", "ff7/tifa lockhart/tifa.png", "unsorted/crossover.png"], OnDisk());
	}

	private async Task<(KuraApp Kura, LibraryResponse Library)> RenamingAsync()
	{
		MakeImages(RenamingFiles);

		var kura = Start();
		var library = await kura.AddIndexed(LibraryFolder, RenamingFiles.Length);
		await kura.Import(
			library.Id,
			new ImportRequest(
				null,
				null,
				null,
				[
					new ImportFolderRequest("horses", new FolderGivesRequest([new TypedTagRequest("series:umamusume", null)], [], false)),
					new ImportFolderRequest(
						"hatsune miku",
						new FolderGivesRequest([new TypedTagRequest("series:vocaloid", null), new TypedTagRequest("character:hatsune_miku", null)], [], false)),
				],
				false));
		return (kura, library);
	}

	private static async Task AddAliasAsync(KuraApp kura, string libraryId, int tagId, string alias) =>
		Assert.Equal(
			HttpStatusCode.NoContent,
			(await kura.Client.PostAsJsonAsync($"/api/libraries/{libraryId}/tags/{tagId}/aliases", new AddAliasRequest(alias), KuraApp.Json)).StatusCode);

	private async Task MovedAsync(KuraApp kura, string libraryId, string to) =>
		await KuraApp.Eventually(async () => await IndexedAsync(kura, libraryId), paths => paths.Contains(to) && File.Exists(Path.Combine(LibraryFolder, to)), $"a file moved to {to}");

	private static async Task<List<string>> IndexedAsync(KuraApp kura, string libraryId)
	{
		var paths = new List<string>();
		foreach (var image in await kura.Images(libraryId))
		{
			paths.AddRange((await kura.Details(libraryId, image.Id)).Files.Where(f => !f.Missing).Select(f => f.Path));
		}

		return [.. paths.Order(StringComparer.Ordinal)];
	}
}
