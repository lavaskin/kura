using System.Net;
using System.Net.Http.Json;
using Kura.Libraries;
using Kura.Models;

namespace Kura.Tests.Integration;

public sealed class FolderLevelTests : LibraryFolderTest
{
	private static readonly string[] Files = ["genshin/hutao/hutao.png", "minah/minah-chaerin.png", "minah/solo.png", "_tosort/new.png"];

	[Fact]
	public async Task The_folder_levels_nesting_and_fallback_are_saved_together_and_the_imports_review_starts_from_them_and_a_category_twice_or_one_the_library_doesnt_have_is_refused()
	{
		var (kura, library) = await AddedAsync();
		var ids = await kura.CategoryIds(library.Id);

		var saved = await KuraApp.Succeeded<List<CategoryResponse>>(
			await SaveAsync(kura, library.Id, new FolderLevelsRequest([ids["character"], ids["series"]], false, ids["artist"])));
		var status = await kura.Library(library.Id);
		var review = await kura.Review(library.Id);

		Assert.Equal(
			[("artist", null), ("series", 2), ("character", 1), ("general", null), ("meta", null)],
			saved.Select(c => (c.Name, c.FolderLevel)));
		Assert.Equal([ids["character"]], status.Levels);
		Assert.Equal((false, ids["artist"]), (status.NestedLevels, status.FallbackCategoryId));
		Assert.Equal([ids["character"], ids["series"]], review.Levels);
		Assert.False(review.Nested);

		Assert.Contains(
			"only be one folder level",
			await KuraApp.Refused(await SaveAsync(kura, library.Id, new FolderLevelsRequest([ids["series"], ids["series"]], true, null)), HttpStatusCode.BadRequest));
		Assert.Equal(
			"Couldn't save the folder levels: series is a folder level, so it can't be the fallback category too.",
			await KuraApp.Refused(await SaveAsync(kura, library.Id, new FolderLevelsRequest([ids["series"]], true, ids["series"])), HttpStatusCode.BadRequest));
		Assert.Contains(
			"no such category",
			await KuraApp.Refused(await SaveAsync(kura, library.Id, new FolderLevelsRequest([99], true, null)), HttpStatusCode.BadRequest));
		Assert.Contains(
			"no such category",
			await KuraApp.Refused(await SaveAsync(kura, library.Id, new FolderLevelsRequest([ids["series"]], true, 99)), HttpStatusCode.BadRequest));
		await KuraApp.Refused(await SaveAsync(kura, library.Id, new FolderLevelsRequest(null, true, null)), HttpStatusCode.BadRequest);
		Assert.Equal(ids["artist"], (await kura.Library(library.Id)).FallbackCategoryId);
	}

	[Fact]
	public async Task An_import_that_makes_the_fallback_a_level_clears_it_and_deleting_a_levels_category_moves_the_levels_below_it_up()
	{
		var (kura, library) = await AddedAsync();
		var ids = await kura.CategoryIds(library.Id);
		await KuraApp.Succeeded<List<CategoryResponse>>(await SaveAsync(kura, library.Id, new FolderLevelsRequest([ids["series"], ids["character"]], true, ids["artist"])));

		var imported = await kura.Import(library.Id, new ImportRequest([ids["artist"], ids["character"]], true, null, null, false));

		Assert.Equal([ids["artist"], ids["character"]], imported.Levels);
		Assert.Equal((true, null), (imported.NestedLevels, imported.FallbackCategoryId));

		var deleted = await KuraApp.Succeeded<List<CategoryResponse>>(await kura.Client.DeleteAsync($"/api/libraries/{library.Id}/categories/{ids["artist"]}"));

		Assert.Equal([("series", null), ("character", 1), ("general", null), ("meta", null)], deleted.Select(c => (c.Name, c.FolderLevel)));
		Assert.Equal([ids["character"]], (await kura.Library(library.Id)).Levels);
	}

	[Fact]
	public async Task Changing_the_folder_levels_turns_keep_sorted_off_only_when_they_change_and_the_fallback_places_an_image_with_no_other_place_until_its_category_is_deleted()
	{
		var (kura, library) = await AddedAsync();
		var ids = await kura.CategoryIds(library.Id);
		await kura.Import(
			library.Id,
			new ImportRequest(
				null,
				null,
				null,
				[
					new ImportFolderRequest("minah", new FolderGivesRequest([new TypedTagRequest("artist:minah", null)], [], false)),
					new ImportFolderRequest("_tosort", new FolderGivesRequest([], [], true)),
				],
				false));
		int both = (await kura.Images(library.Id)).Single(i => i.FileName == "minah-chaerin.png").Id;
		await kura.Tag(library.Id, both, "character:kotone");
		await kura.Tag(library.Id, both, "character:chaerin");
		await TidyAsync(kura, library.Id);

		Assert.Equal(["_tosort/new.png", "genshin/hutao/hutao.png", "unsorted/minah-chaerin.png", "unsorted/solo.png"], OnDisk());

		await KuraApp.Succeeded<List<CategoryResponse>>(await SaveAsync(kura, library.Id, new FolderLevelsRequest([ids["series"], ids["character"]], true, null)));

		Assert.True((await kura.Library(library.Id)).KeepSorted);

		await KuraApp.Succeeded<List<CategoryResponse>>(
			await SaveAsync(kura, library.Id, new FolderLevelsRequest([ids["series"], ids["character"]], true, ids["artist"])));
		var summary = (await kura.Client.GetFromJsonAsync<TidyResponse>($"/api/libraries/{library.Id}/tidy", KuraApp.Json))!;

		Assert.False((await kura.Library(library.Id)).KeepSorted);
		Assert.Equal(2, summary.Plan.Files);
		Assert.Equal(["minah"], summary.Plan.NewFolders);

		await TidyAsync(kura, library.Id);

		Assert.Equal(["_tosort/new.png", "genshin/hutao/hutao.png", "minah/minah-chaerin.png", "minah/solo.png"], OnDisk());

		await KuraApp.Succeeded<List<CategoryResponse>>(await kura.Client.DeleteAsync($"/api/libraries/{library.Id}/categories/{ids["artist"]}"));
		var deleted = await kura.Library(library.Id);

		Assert.Equal((false, null), (deleted.KeepSorted, deleted.FallbackCategoryId));
		Assert.Equal(2, (await kura.Client.GetFromJsonAsync<TidyResponse>($"/api/libraries/{library.Id}/tidy", KuraApp.Json))!.Plan.Files);
	}

	private async Task<(KuraApp Kura, LibraryResponse Library)> AddedAsync()
	{
		int seed = 0;
		foreach (string file in Files)
		{
			TestMedia.Image(LibraryFolder, file, ++seed);
		}

		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, Files.Length);
		return (kura, library);
	}

	private static Task<HttpResponseMessage> SaveAsync(KuraApp kura, string libraryId, FolderLevelsRequest request) =>
		kura.Client.PutAsJsonAsync($"/api/libraries/{libraryId}/folder-levels", request, KuraApp.Json);

	private static async Task TidyAsync(KuraApp kura, string libraryId)
	{
		var response = await kura.Client.PostAsync($"/api/libraries/{libraryId}/tidy", null);
		Assert.True(response.StatusCode == HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync());
		await KuraApp.Eventually(() => kura.Library(libraryId), library => library.Tidying is null, "the library tidied");
	}

	private List<string> OnDisk() =>
	[
		.. Directory.GetFiles(LibraryFolder, "*.png", SearchOption.AllDirectories)
			.Select(path => Path.GetRelativePath(LibraryFolder, path))
			.Where(path => !path.StartsWith(Library.KuraFolderName, StringComparison.Ordinal))
			.Order(StringComparer.Ordinal),
	];
}
