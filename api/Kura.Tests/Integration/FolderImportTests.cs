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
		Assert.Empty(folders["genshin/hutao/_lewd"].Gives.Tags);
		Assert.Equal(FolderOrigin.Undecided, folders["genshin/hutao/_lewd"].Origin);
		Assert.Equal(["lewd"], review.Names.Single(n => n.Name == "_lewd").Suggested.Tags.Select(t => t.Name));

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

		var again = await kura.Review(library.Id);
		var lewd = again.Names.Single(n => n.Name == "_lewd");
		var remembered = again.Folders.ToDictionary(f => f.Path);

		Assert.Equal((true, true, 0), (lewd.Same, lewd.Decided, lewd.Gives.Tags.Count));
		Assert.Equal([Rating.Questionable, Rating.Explicit], lewd.Gives.Ratings);
		Assert.False(again.Names.Single(n => n.Name == "mari").Decided);
		Assert.Equal(FolderOrigin.Corrected, remembered["genshin"].Origin);
		Assert.Equal([(await kura.FindTag(library.Id, "genshin_impact")).Id], remembered["genshin"].Gives.Tags.Select(t => t.Id));
		Assert.Equal((FolderOrigin.Corrected, true), (remembered["_tosort"].Origin, remembered["_tosort"].Gives.Inbox));
		Assert.Equal(FolderOrigin.InInbox, remembered["_tosort/batch"].Origin);
	}

	[Fact]
	public async Task Importing_with_names_left_undecided_gives_their_folders_nothing_and_leaves_their_images_in_the_inbox_regression_an_undecided_tosort_archived_its_images_and_an_undecided_lewd_left_its_images_unrated()
	{
		TestMedia.Image(LibraryFolder, "genshin/hutao/hutao.png", 1);
		TestMedia.Image(LibraryFolder, "genshin/hutao/_lewd/lewd.png", 2);
		TestMedia.Image(LibraryFolder, "genshin/raiden/_lewd/raiden-lewd.png", 3);
		TestMedia.Image(LibraryFolder, "_tosort/unsorted.png", 4);
		TestMedia.Image(LibraryFolder, "genshin/_tosort/genshin-unsorted.png", 5);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 5);

		await kura.Import(library.Id, new ImportRequest(null, null, null, null, false));
		var images = (await kura.Images(library.Id)).ToDictionary(i => i.FileName);

		Assert.Equal(["hutao.png"], images.Values.Where(i => i.Archived).Select(i => i.FileName));
		Assert.Equal((Rating.Unrated, Rating.Unrated), (images["lewd.png"].Rating, images["raiden-lewd.png"].Rating));
		Assert.Equal(["genshin", "hutao"], (await kura.Details(library.Id, images["lewd.png"].Id)).Tags.Select(t => t.Name));
		Assert.Empty((await kura.Details(library.Id, images["unsorted.png"].Id)).Tags);
		Assert.Equal(["genshin"], (await kura.Details(library.Id, images["genshin-unsorted.png"].Id)).Tags.Select(t => t.Name));
		Assert.DoesNotContain((await kura.Tags(library.Id)).Tags, t => t.Name is "tosort" or "lewd");
	}

	[Fact]
	public async Task A_new_file_in_a_folder_whose_images_all_share_tags_gets_them_and_importing_again_starts_from_the_last_imports_choices_and_only_adds_tags()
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
			HttpStatusCode.OK,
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
		await kura.Import(library.Id, new ImportRequest(null, null, null, null, Implications: true));
		var imported = (await kura.Images(library.Id)).ToDictionary(i => i.FileName);

		Assert.Equal(["genshin", "zhongli"], (await kura.Details(library.Id, imported["zhongli.png"].Id)).Tags.Select(t => t.Name));
		Assert.False(imported["also-later.png"].Archived);
		Assert.Empty((await kura.Details(library.Id, imported["also-later.png"].Id)).Tags);
		Assert.Equal(
			[("genshin", TagSource.Folder), ("hutao", TagSource.Folder), ("twin_tails", TagSource.Hand)],
			(await kura.Details(library.Id, images["a.png"])).Tags.Select(t => (t.Name, t.Source!.Value)));
		Assert.Equal(Rating.Explicit, (await kura.Details(library.Id, images["a.png"])).Image.Rating);
	}

	[Fact]
	public async Task An_import_with_a_choice_kura_cant_use_is_refused_saying_which_and_the_levels_chosen_are_kept()
	{
		TestMedia.Image(LibraryFolder, "toyota/supra/a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		var categories = await kura.CategoryIds(library.Id);

		async Task<string> Refused(ImportRequest request, HttpStatusCode status = HttpStatusCode.BadRequest) =>
			await KuraApp.Refused(await kura.PostImport(library.Id, request), status);

		Assert.Equal(
			"Couldn't import the folders: there's no folder nissan in this library.",
			await Refused(new ImportRequest(null, null, null, [new ImportFolderRequest("nissan", Inbox)], false)));
		Assert.Equal(
			"The request couldn't be read (folders[0].path).",
			await Refused(new ImportRequest(null, null, null, [new ImportFolderRequest(null, Inbox)], false)));
		Assert.Equal(
			"The request couldn't be read (names[0].name).",
			await Refused(new ImportRequest(null, null, [new ImportNameRequest(null, true, Lewd)], null, false)));
		Assert.Equal(
			"Couldn't review the folders: toyota can only be rated general, sensitive, questionable or explicit.",
			await KuraApp.Refused(
				await kura.PostReview(library.Id, new ImportRequest(null, null, null, [new ImportFolderRequest("toyota", new FolderGivesRequest([], [Rating.Unrated], false))], false)),
				HttpStatusCode.BadRequest));
		Assert.Equal(
			"Couldn't import the folders: a category can only be one folder level.",
			await Refused(new ImportRequest([categories["series"], categories["series"]], null, null, null, false)));
		Assert.Equal(
			"Couldn't import the folders: there's no such category in this library.",
			await Refused(new ImportRequest([999], null, null, null, false)));
		Assert.Equal(
			"Couldn't import the folders: there's no such category in this library.",
			await Refused(new ImportRequest(null, null, null, [new ImportFolderRequest("toyota", new FolderGivesRequest([new TypedTagRequest("toyota", 999)], [], false))], false)));
		Assert.Equal(
			"Couldn't import the folders: a tag's name can't start with -, which searches use.",
			await Refused(new ImportRequest(null, null, null, [new ImportFolderRequest("toyota", new FolderGivesRequest([new TypedTagRequest("-toyota", null)], [], false))], false)));

		await KuraApp.Succeeded<LibraryResponse>(await kura.Client.PatchAsJsonAsync($"/api/libraries/{library.Id}", new ChangeLibraryRequest(false), KuraApp.Json));

		Assert.Equal(
			"Couldn't import the folders: ratings are off in this library. Turn them on in its settings.",
			await Refused(new ImportRequest(null, null, [new ImportNameRequest("supra", true, Lewd)], null, false), HttpStatusCode.Conflict));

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

	[Fact]
	public async Task Importing_straight_after_a_file_is_saved_waits_for_the_folder_watcher_to_pass_it_on_and_tags_it()
	{
		TestMedia.Image(LibraryFolder, "genshin/hutao/a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);

		TestMedia.Image(LibraryFolder, "genshin/zhongli/zhongli.png", 2);
		await kura.Import(library.Id, new ImportRequest(null, null, null, null, false));
		var images = (await kura.Images(library.Id)).ToDictionary(i => i.FileName);

		Assert.Equal(["genshin", "zhongli"], (await kura.Details(library.Id, images["zhongli.png"].Id)).Tags.Select(t => t.Name));
		Assert.True(images["zhongli.png"].Archived);
	}

	[Fact]
	public async Task A_tag_deleted_while_the_import_waits_for_indexing_is_left_out_rather_than_stopping_the_import()
	{
		string waiting = Path.Combine(ConfigFolder, "game-running");
		File.WriteAllText(waiting, "");
		TestMedia.Image(LibraryFolder, "genshin/hutao/a.png", 1);
		TestMedia.Image(LibraryFolder, "genshin/raiden/b.png", 2);
		var kura = Start($"test -e '{waiting}'");
		var library = await kura.AddLibrary(LibraryFolder);
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Indexing?.Paused == true, "indexing to pause");
		Assert.Equal(HttpStatusCode.Accepted, (await kura.PostImport(library.Id, new ImportRequest(null, null, null, null, false))).StatusCode);
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Importing is not null, "the import to start");

		Assert.True((await kura.Client.DeleteAsync($"/api/libraries/{library.Id}/tags/{(await kura.FindTag(library.Id, "hutao")).Id}")).IsSuccessStatusCode);
		File.Delete(waiting);
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Importing is null && l.ImportedAt is not null, "the folders imported");
		var images = (await kura.Images(library.Id)).ToDictionary(i => i.FileName);

		Assert.Equal(["genshin"], (await kura.Details(library.Id, images["a.png"].Id)).Tags.Select(t => t.Name));
		Assert.Equal(["genshin", "raiden"], (await kura.Details(library.Id, images["b.png"].Id)).Tags.Select(t => t.Name));
		Assert.Equal((false, true), (images["a.png"].Archived, images["b.png"].Archived));
	}

	[Fact]
	public async Task A_new_file_gets_nothing_from_fewer_than_three_neighbours_or_when_its_loose_in_the_librarys_own_folder()
	{
		TestMedia.Image(LibraryFolder, "genshin/raiden/a.png", 1);
		TestMedia.Image(LibraryFolder, "genshin/raiden/b.png", 2);
		foreach (var (file, seed) in new[] { ("x.png", 3), ("y.png", 4), ("z.png", 5) })
		{
			TestMedia.Image(LibraryFolder, file, seed);
		}

		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 5);
		var everything = new FolderGivesRequest([new TypedTagRequest("anime", null)], [], false);
		await kura.Import(library.Id, new ImportRequest(null, null, null, [new ImportFolderRequest("", everything)], false));

		TestMedia.Image(LibraryFolder, "genshin/raiden/c.png", 6);
		TestMedia.Image(LibraryFolder, "w.png", 7);
		var later = (await kura.ImagesWhen(library.Id, list => list.Count == 7, "the new files indexed")).ToDictionary(i => i.FileName);

		Assert.Equal(["genshin", "raiden", "anime"], (await kura.Details(library.Id, later["a.png"].Id)).Tags.Select(t => t.Name));
		Assert.True(later["x.png"].Archived);
		Assert.Empty((await kura.Details(library.Id, later["c.png"].Id)).Tags);
		Assert.Empty((await kura.Details(library.Id, later["w.png"].Id)).Tags);
		Assert.False(later["c.png"].Archived || later["w.png"].Archived);
	}

	[Fact]
	public async Task Resolving_a_typed_tag_says_what_it_would_tag_with_and_only_a_category_typed_before_a_new_one()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		var categories = await kura.CategoryIds(library.Id);
		var image = (await kura.Images(library.Id)).Single();
		var tagged = await kura.Tag(library.Id, image.Id, "character:hu_tao");
		Assert.True((await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/tags/{tagged.TagId}/aliases", new AddAliasRequest("hutao"), KuraApp.Json)).IsSuccessStatusCode);

		async Task<TypedTagResponse> Resolve(string name) => await KuraApp.Succeeded<TypedTagResponse>(await kura.GetResolve(library.Id, name));

		Assert.Equal(new TypedTagResponse(tagged.TagId, "hu_tao", categories["character"]), await Resolve("hutao"));
		Assert.Equal(new TypedTagResponse(null, "genshin_impact", categories["series"]), await Resolve("series:Genshin Impact"));
		Assert.Equal(new TypedTagResponse(null, "honkai_star_rail", null), await Resolve("honkai_star_rail"));
		Assert.Equal(
			"Couldn't add the tag: a tag's name can't start with -, which searches use.",
			await KuraApp.Refused(await kura.GetResolve(library.Id, "-hsr"), HttpStatusCode.BadRequest));
	}

	[Fact]
	public async Task Reimporting_when_a_previously_repeated_same_name_remains_in_only_one_folder_keeps_its_decision_and_inbox_status_regression_the_saved_decision_was_dropped()
	{
		TestMedia.Image(LibraryFolder, "_tosort/a.png", 1);
		string second = TestMedia.Image(LibraryFolder, "genshin/_tosort/b.png", 2);
		TestMedia.Image(LibraryFolder, "genshin/hutao/c.png", 3);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 3);
		await kura.Import(library.Id, new ImportRequest(null, null, [new ImportNameRequest("_tosort", true, Inbox)], null, false));

		File.Delete(second);
		Directory.Delete(Path.GetDirectoryName(second)!);
		TestMedia.Image(LibraryFolder, "_tosort/d.png", 4);
		await kura.ImagesWhen(library.Id, list => list.Count == 3 && list.Any(i => i.FileName == "d.png"), "the deleted copy gone and the new file indexed");

		var review = await kura.Review(library.Id);
		var saved = Assert.Single(review.Names);
		Assert.Equal(("_tosort", 1, true, true, true), (saved.Name, saved.Folders, saved.Same, saved.Decided, saved.Gives.Inbox));
		Assert.Equal((FolderOrigin.Name, true), (review.Folders.Single(f => f.Path == "_tosort").Origin, review.Folders.Single(f => f.Path == "_tosort").Gives.Inbox));

		await kura.Import(library.Id, new ImportRequest(null, null, null, null, false));
		var images = (await kura.Images(library.Id)).ToDictionary(i => i.FileName);

		Assert.False(images["d.png"].Archived);
		Assert.Empty((await kura.Details(library.Id, images["d.png"].Id)).Tags);
		var after = await kura.Review(library.Id);
		Assert.Equal(("_tosort", true, true), (after.Names.Single().Name, after.Names.Single().Decided, after.Names.Single().Gives.Inbox));
	}

	[Fact]
	public async Task A_character_folder_inside_a_joined_crossover_folder_does_not_imply_both_parent_series_regression_it_implied_every_series_and_went_to_unsorted()
	{
		TestMedia.Image(LibraryFolder, "genshin/hutao/a.png", 1);
		TestMedia.Image(LibraryFolder, "honkai/mei/b.png", 2);
		TestMedia.Image(LibraryFolder, "genshin_honkai/keqing/c.png", 3);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 3);

		await kura.Import(library.Id, new ImportRequest(null, null, null, null, Implications: true));

		Assert.Equal(["genshin"], (await kura.TagDetails(library.Id, (await kura.FindTag(library.Id, "hutao")).Id)).Parents.Select(t => t.Name));
		Assert.Equal(["honkai"], (await kura.TagDetails(library.Id, (await kura.FindTag(library.Id, "mei")).Id)).Parents.Select(t => t.Name));
		Assert.Empty((await kura.TagDetails(library.Id, (await kura.FindTag(library.Id, "keqing")).Id)).Parents);
	}

	[Fact]
	public async Task Neighbours_excludes_subfolder_files_in_a_folder_with_multiple_emoji_regression_utf16_length_skipped_past_the_subfolders_slash()
	{
		const string EmojiFolder = "\U0001F3A8\U0001F3A8";
		foreach (var (file, seed) in new[] { ("1.png", 1), ("2.png", 2), ("3.png", 3) })
		{
			TestMedia.Image(LibraryFolder, $"{EmojiFolder}/a/{file}", seed);
		}

		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 3);
		await kura.Import(library.Id, new ImportRequest(null, null, null, null, false));

		TestMedia.Image(LibraryFolder, $"{EmojiFolder}/loose.png", 4);
		var afterSubfolder = (await kura.ImagesWhen(library.Id, list => list.Count == 4, "the loose image in the emoji folder indexed")).ToDictionary(i => i.FileName);

		Assert.False(afterSubfolder["loose.png"].Archived);
		Assert.Empty((await kura.Details(library.Id, afterSubfolder["loose.png"].Id)).Tags);
	}
}
