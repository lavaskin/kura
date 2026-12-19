using System.Net;
using System.Net.Http.Json;
using Kura.Data;
using Kura.Folders;
using Kura.Models;

namespace Kura.Tests.Integration;

public sealed class FolderImportTests : LibraryFolderTest
{
	private static readonly FolderGivesRequest Lewd = new([], [Rating.Questionable, Rating.Explicit], Inbox: false);
	private static readonly FolderGivesRequest Inbox = new([], [], Inbox: true);

	[Fact]
	public async Task Importing_tags_each_image_from_its_folders_with_corrections_and_names_decided_once_and_archives_the_sorted_ones()
	{
		TestMedia.Image(LibraryFolder, "genshin/hutao/hutao.png", 1);
		TestMedia.Image(LibraryFolder, "genshin/hutao/_lewd/lewd.png", 2);
		TestMedia.Image(LibraryFolder, "genshin/raiden/raiden.png", 3);
		TestMedia.Image(LibraryFolder, "genshin/hutao_raiden/both.png", 4);
		TestMedia.Image(LibraryFolder, "blue archive/mari/mari.png", 5);
		TestMedia.Image(LibraryFolder, "blue archive/_lewd/blue-lewd.png", 6);
		TestMedia.Image(LibraryFolder, "evangelion/mari/mari-eva.png", 7);
		TestMedia.Image(LibraryFolder, "_tosort/unsorted.png", 8);
		TestMedia.Image(LibraryFolder, "_tosort/batch/batch.png", 9);
		TestMedia.Image(LibraryFolder, "loose.png", 10);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 10);
		var categories = await kura.CategoryIds(library.Id);

		var review = await kura.Review(library.Id);
		var folders = review.Folders.ToDictionary(f => f.Path);

		Assert.Equal([categories["series"], categories["character"]], review.Levels);
		Assert.True(review.Nested);
		Assert.Equal([("_lewd", 2, true), ("mari", 2, false)], review.Names.Select(n => (n.Name, n.Folders, n.Same)));
		Assert.Equal(
			["", "blue archive", "blue archive/mari", "blue archive/_lewd", "evangelion", "evangelion/mari", "genshin", "genshin/hutao", "genshin/hutao/_lewd", "genshin/hutao_raiden", "genshin/raiden", "_tosort", "_tosort/batch"],
			folders.Keys);
		Assert.Equal((10, true), (folders[""].Files, folders[""].Gives.Inbox));
		Assert.Equal([("genshin", categories["series"])], folders["genshin"].Gives.Tags.Select(t => (t.Name, t.CategoryId)));
		Assert.Equal(["mari_(blue_archive)"], folders["blue archive/mari"].Gives.Tags.Select(t => t.Name));
		Assert.Equal(["hutao", "raiden"], folders["genshin/hutao_raiden"].Gives.Tags.Select(t => t.Name));
		Assert.Equal(["lewd"], folders["genshin/hutao/_lewd"].Gives.Tags.Select(t => t.Name));
		Assert.Equal(FolderOrigin.Name, folders["genshin/hutao/_lewd"].Origin);

		var choices = new ImportRequest(
			null,
			null,
			[new ImportNameRequest("_lewd", true, Lewd)],
			[
				new ImportFolderRequest("genshin", new FolderGivesRequest([new TypedTagRequest("series:genshin_impact", null)], [], false)),
				new ImportFolderRequest("_tosort", Inbox),
			],
			Implications: true);
		var corrected = (await kura.Review(library.Id, choices)).Folders.ToDictionary(f => f.Path);

		Assert.Equal((FolderOrigin.InInbox, 0), (corrected["_tosort/batch"].Origin, corrected["_tosort/batch"].Gives.Tags.Count));
		Assert.Equal(FolderOrigin.Corrected, corrected["genshin"].Origin);

		await kura.Import(library.Id, choices);

		var images = (await kura.Images(library.Id)).ToDictionary(i => i.FileName);
		Assert.Equal(
			["blue-lewd.png", "both.png", "hutao.png", "lewd.png", "mari-eva.png", "mari.png", "raiden.png"],
			images.Values.Where(i => i.Archived).Select(i => i.FileName).Order(StringComparer.Ordinal));
		Assert.Equal(
			[("genshin_impact", TagSource.Folder, "hutao"), ("hutao", TagSource.Folder, "")],
			(await kura.Details(library.Id, images["hutao.png"].Id)).Tags.Select(t => (t.Name, t.Source!.Value, string.Join(",", t.ImpliedBy))));
		Assert.Equal((Rating.Questionable, Rating.Questionable), (images["lewd.png"].Rating, images["blue-lewd.png"].Rating));
		Assert.Equal(["genshin_impact", "hutao", "raiden"], (await kura.Details(library.Id, images["both.png"].Id)).Tags.Select(t => t.Name));
		Assert.Empty((await kura.Details(library.Id, images["batch.png"].Id)).Tags);
		Assert.Equal(["genshin_impact"], (await kura.TagDetails(library.Id, (await kura.FindTag(library.Id, "raiden")).Id)).Parents.Select(t => t.Name));
		Assert.Equal(["evangelion"], (await kura.TagDetails(library.Id, (await kura.FindTag(library.Id, "mari_(evangelion)")).Id)).Parents.Select(t => t.Name));
	}

	[Fact]
	public async Task A_new_file_in_a_folder_whose_images_all_share_tags_gets_them_and_importing_again_only_adds_tags()
	{
		foreach (var (file, seed) in new[] { ("a.png", 1), ("b.png", 2), ("c.png", 3) })
		{
			TestMedia.Image(LibraryFolder, $"genshin/hutao/{file}", seed);
		}

		TestMedia.Image(LibraryFolder, "_tosort/unsorted.png", 4);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 4);
		var choices = new ImportRequest(null, null, null, [new ImportFolderRequest("_tosort", Inbox)], Implications: true);
		await kura.Import(library.Id, choices);
		var images = (await kura.Images(library.Id)).ToDictionary(i => i.FileName, i => i.Id);
		await kura.Tag(library.Id, images["a.png"], "twin_tails");
		Assert.Equal(
			HttpStatusCode.NoContent,
			(await kura.ChangeImages(library.Id, new ChangeImagesRequest([images["a.png"], images["b.png"], images["c.png"]], null, Rating.Explicit))).StatusCode);

		TestMedia.Image(LibraryFolder, "genshin/hutao/saved-later.png", 5);
		TestMedia.Image(LibraryFolder, "_tosort/also-later.png", 6);
		var later = (await kura.ImagesWhen(library.Id, list => list.Count == 6, "the new files indexed")).ToDictionary(i => i.FileName);

		Assert.Equal((true, Rating.Explicit), (later["saved-later.png"].Archived, later["saved-later.png"].Rating));
		Assert.Equal(
			[("genshin", TagSource.Folder), ("hutao", TagSource.Folder)],
			(await kura.Details(library.Id, later["saved-later.png"].Id)).Tags.Select(t => (t.Name, t.Source!.Value)));
		Assert.False(later["also-later.png"].Archived);
		Assert.Empty((await kura.Details(library.Id, later["also-later.png"].Id)).Tags);

		TestMedia.Image(LibraryFolder, "genshin/zhongli/zhongli.png", 7);
		await kura.ImagesWhen(library.Id, list => list.Count == 7, "the new folder's file indexed");
		await kura.Import(library.Id, choices);

		Assert.Equal(["genshin", "zhongli"], (await kura.Details(library.Id, (await kura.Images(library.Id)).Single(i => i.FileName == "zhongli.png").Id)).Tags.Select(t => t.Name));
		Assert.Equal(
			[("genshin", TagSource.Folder), ("hutao", TagSource.Folder), ("twin_tails", TagSource.Hand)],
			(await kura.Details(library.Id, images["a.png"])).Tags.Select(t => (t.Name, t.Source!.Value)));
		Assert.Equal(Rating.Explicit, (await kura.Details(library.Id, images["a.png"])).Image.Rating);
	}

	[Fact]
	public async Task An_import_with_ratings_in_a_library_with_them_off_or_a_folder_that_isnt_there_is_refused_and_the_levels_chosen_are_kept()
	{
		TestMedia.Image(LibraryFolder, "toyota/supra/a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		var categories = await kura.CategoryIds(library.Id);

		Assert.Equal(
			"Couldn't import the folders: there's no folder nissan in this library.",
			await KuraApp.Refused(await kura.PostImport(library.Id, new ImportRequest(null, null, null, [new ImportFolderRequest("nissan", Inbox)], false)), HttpStatusCode.BadRequest));
		Assert.Equal(
			"Couldn't review the folders: toyota's ratings are general, sensitive, questionable or explicit.",
			await KuraApp.Refused(
				await kura.PostReview(library.Id, new ImportRequest(null, null, null, [new ImportFolderRequest("toyota", new FolderGivesRequest([], [Rating.Unrated], false))], false)),
				HttpStatusCode.BadRequest));

		await KuraApp.Succeeded<LibraryResponse>(await kura.Client.PatchAsJsonAsync($"/api/libraries/{library.Id}", new ChangeLibraryRequest(false), KuraApp.Json));

		Assert.Equal(
			"Couldn't import the folders: ratings are off in this library. Turn them on in its settings.",
			await KuraApp.Refused(
				await kura.PostImport(library.Id, new ImportRequest(null, null, [new ImportNameRequest("supra", true, Lewd)], null, false)),
				HttpStatusCode.Conflict));

		await kura.Import(library.Id, new ImportRequest([categories["general"]], false, null, null, false));
		var review = await kura.Review(library.Id);

		Assert.Equal([categories["general"]], review.Levels);
		Assert.False(review.Nested);
		Assert.Equal(["supra", "toyota"], (await kura.Details(library.Id, (await kura.Images(library.Id)).Single().Id)).Tags.Select(t => t.Name));
	}

	[Fact]
	public async Task Importing_while_the_library_is_still_being_indexed_waits_for_indexing_and_tags_every_image_not_only_those_indexed_so_far()
	{
		string waiting = Path.Combine(ConfigFolder, "game-running");
		File.WriteAllText(waiting, "");
		TestMedia.Image(LibraryFolder, "genshin/hutao/a.png", 1);
		TestMedia.Image(LibraryFolder, "genshin/raiden/b.png", 2);
		var kura = Start($"test -e '{waiting}'");
		var library = await kura.AddLibrary(LibraryFolder);
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Indexing?.Paused == true, "indexing to pause");

		Assert.Equal(HttpStatusCode.Accepted, (await kura.PostImport(library.Id, new ImportRequest(null, null, null, null, false))).StatusCode);
		var waitingForIndexing = await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Importing is not null, "the import to start");

		Assert.Equal((0, 2), (waitingForIndexing.Importing!.Done, waitingForIndexing.Importing.Images));
		File.Delete(waiting);
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Importing is null && l.ImportedAt is not null, "the folders imported");
		var images = (await kura.Images(library.Id)).ToDictionary(i => i.FileName);

		Assert.True(images.Values.All(i => i.Archived));
		Assert.Equal(["genshin", "hutao"], (await kura.Details(library.Id, images["a.png"].Id)).Tags.Select(t => t.Name));
		Assert.Equal(["genshin", "raiden"], (await kura.Details(library.Id, images["b.png"].Id)).Tags.Select(t => t.Name));
	}
}
