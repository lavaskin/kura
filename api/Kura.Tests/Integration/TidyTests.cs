using System.Net;
using System.Net.Http.Json;
using System.Runtime.Versioning;
using Kura.Data;
using Kura.Desktop;
using Kura.Libraries;
using Kura.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace Kura.Tests.Integration;

public sealed class TidyTests : LibraryFolderTest
{
	private static readonly FolderGivesRequest Lewd = new([], [Rating.Questionable, Rating.Explicit], Inbox: false);
	private static readonly FolderGivesRequest Inbox = new([], [], Inbox: true);

	private static readonly ImportRequest Choices = new(
		null,
		null,
		[new ImportNameRequest("_lewd", true, Lewd)],
		[
			new ImportFolderRequest("minah", new FolderGivesRequest([new TypedTagRequest("artist:minah", null)], [], false)),
			new ImportFolderRequest("mai shiranui", new FolderGivesRequest([new TypedTagRequest("character:mai_shiranui", null)], [], false)),
			new ImportFolderRequest("_tosort", Inbox),
		],
		Implications: true);

	private static readonly string[] Unsorted =
	[
		"genshin/hutao/hutao.png",
		"genshin/hutao/_lewd/hutao.png",
		"genshin/raiden/raiden.png",
		"genshin/raiden/_lewd/raiden-lewd.png",
		"genshin/raiden/bikini set/raiden-bikini.png",
		"genshin/yae.png",
		"minah/minah.png",
		"mai shiranui/mai.png",
		"mai shiranui/_lewd/mai-lewd.png",
		"_tosort/new.png",
	];

	private static readonly string[] Tidied =
	[
		"genshin/hutao/hutao (1).png",
		"genshin/hutao/hutao.png",
		"genshin/raiden/raiden-bikini.png",
		"genshin/raiden/raiden-lewd.png",
		"genshin/raiden/raiden.png",
		"genshin/yae miko/yae.png",
		"mai shiranui/mai-lewd.png",
		"mai shiranui/mai.png",
		"unsorted/minah.png",
		"_tosort/new.png",
	];

	[Fact]
	public async Task The_first_tidy_shows_what_it_would_do_then_moves_each_archived_file_into_its_place_and_keeps_the_library_sorted()
	{
		var (kura, library) = await ImportedAsync();
		var before = await kura.Library(library.Id);
		var summary = await TidyOf(kura, library.Id);

		var categories = await kura.CategoryIds(library.Id);

		Assert.Equal((false, false, null), (before.KeepSorted, before.TidiedAt is not null, before.MovedAt));
		Assert.Equal([categories["series"], categories["character"]], before.Levels);
		Assert.Equal((6, 5, false, true), (summary.Plan.Files, summary.Plan.Folders, summary.Plan.Retrying, summary.Plan.FlattensRatings));
		Assert.Equal(["genshin/yae miko", "unsorted"], summary.Plan.NewFolders);
		Assert.Empty(summary.Plan.InTheWay);
		Assert.Equal(["genshin/hutao/_lewd", "genshin/raiden/_lewd", "mai shiranui/_lewd", "minah"], summary.Plan.RemovedFolders);
		Assert.Equal(
			[("genshin/raiden", 2), ("genshin/hutao", 1), ("genshin/yae miko", 1), ("mai shiranui", 1), ("unsorted", 1)],
			summary.Plan.Gaining.Select(f => (f.Path, f.Files)));
		Assert.Equal(5, summary.Plan.Losing.Count);
		Assert.Null(summary.Last);
		Assert.Equal(Unsorted.Order(StringComparer.Ordinal), OnDisk());

		var tidied = await TidyAsync(kura, library.Id);

		Assert.Equal((true, true, true), (tidied.KeepSorted, tidied.TidiedAt is not null, tidied.MovedAt is not null));
		Assert.Equal(Tidied.Order(StringComparer.Ordinal), OnDisk());
		Assert.Equal(Tidied.Order(StringComparer.Ordinal), await IndexedAsync(kura, library.Id));
		Assert.True(File.Exists(Path.Combine(LibraryFolder, "genshin/raiden/bikini set/notes.txt")));
		Assert.False(Directory.Exists(Path.Combine(LibraryFolder, "minah")));
		Assert.True(Directory.Exists(Path.Combine(LibraryFolder, "_tosort")));
		var after = await TidyOf(kura, library.Id);
		Assert.Equal((0, 6), (after.Plan.Files, after.Last!.Files));

		int fresh = (await kura.Images(library.Id)).Single(i => i.FileName == "new.png").Id;
		await kura.Tag(library.Id, fresh, "series:genshin");
		await kura.Tag(library.Id, fresh, "character:hutao");
		Assert.Equal(HttpStatusCode.OK, (await kura.ChangeImages(library.Id, new ChangeImagesRequest([fresh], true, null))).StatusCode);

		await MovedAsync(kura, library.Id, "genshin/hutao/new.png");
		Assert.True(Directory.Exists(Path.Combine(LibraryFolder, "_tosort")));
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l.MovedAt > tidied.MovedAt, "the move in the library's status");

		var hutao = (await kura.FindTag(library.Id, "hutao")).Id;
		await kura.Untag(library.Id, fresh, hutao);
		await kura.Tag(library.Id, fresh, "character:raiden");

		await MovedAsync(kura, library.Id, "genshin/raiden/new.png");
	}

	[Fact]
	public async Task Undoing_the_last_tidy_puts_its_files_and_folders_back_and_stops_keeping_the_library_sorted()
	{
		var (kura, library) = await ImportedAsync();
		await TidyAsync(kura, library.Id);

		Assert.Equal(HttpStatusCode.Accepted, (await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy/undo", null)).StatusCode);
		var undone = await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Tidying is null && l.TidiedAt is null, "the last Tidy undone");

		Assert.False(undone.KeepSorted);
		Assert.Equal(Unsorted.Order(StringComparer.Ordinal), OnDisk());
		Assert.Equal(Unsorted.Order(StringComparer.Ordinal), await IndexedAsync(kura, library.Id));
		Assert.True(Directory.Exists(Path.Combine(LibraryFolder, "genshin/raiden/_lewd")));
		Assert.False(Directory.Exists(Path.Combine(LibraryFolder, "genshin/yae miko")));
		Assert.False(Directory.Exists(Path.Combine(LibraryFolder, "unsorted")));
		Assert.Null((await TidyOf(kura, library.Id)).Last);
		await KuraApp.Refused(await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy/undo", null), HttpStatusCode.NotFound);
		await KuraApp.Refused(await KeepSortedAsync(kura, library.Id, true), HttpStatusCode.Conflict);
	}

	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task Undo_leaves_a_file_it_cant_put_back_where_it_is_rather_than_listing_it_as_one_kura_couldnt_move()
	{
		var (kura, library) = await ImportedAsync();
		await TidyAsync(kura, library.Id);

		var undone = await LockedAsync("genshin/raiden", () => UndoAsync(kura, library.Id));

		Assert.Equal((0, false), (undone.UnmovedCount, undone.KeepSorted));
		Assert.Empty((await TidyOf(kura, library.Id)).Unmoved);
		Assert.Contains("genshin/raiden/raiden-lewd.png", OnDisk());
		Assert.Contains("minah/minah.png", OnDisk());
	}

	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task A_file_kura_cant_move_stays_where_it_is_and_is_listed_with_why_until_a_tidy_moves_it()
	{
		var (kura, library) = await ImportedAsync();
		var tidied = await LockedAsync("genshin/raiden/_lewd", () => TidyAsync(kura, library.Id));
		var unmoved = (await TidyOf(kura, library.Id)).Unmoved;

		Assert.Equal(1, tidied.UnmovedCount);
		Assert.Equal(
			[("genshin/raiden/_lewd/raiden-lewd.png", "genshin/raiden", "kura isn't allowed to move it.")],
			unmoved.Select(f => (f.Path, f.To, f.Reason)));
		Assert.Contains("genshin/raiden/_lewd/raiden-lewd.png", OnDisk());
		Assert.Contains("genshin/hutao/hutao (1).png", OnDisk());

		var again = await TidyAsync(kura, library.Id);

		Assert.Equal(0, again.UnmovedCount);
		Assert.Empty((await TidyOf(kura, library.Id)).Unmoved);
		Assert.Equal(Tidied.Order(StringComparer.Ordinal), OnDisk());
	}

	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task Retrying_the_files_kura_couldnt_move_adds_them_to_the_last_tidys_undo_regression_a_retry_replaced_the_undo_of_the_whole_tidy()
	{
		var (kura, library) = await ImportedAsync();
		var first = await LockedAsync("genshin/raiden/_lewd", () => TidyAsync(kura, library.Id));
		var retry = await TidyOf(kura, library.Id);

		Assert.Equal((1, true, 5), (retry.Plan.Files, retry.Plan.Retrying, retry.Last!.Files));

		var again = await TidyAsync(kura, library.Id);

		Assert.Equal((first.TidiedAt, 6), (again.TidiedAt, (await TidyOf(kura, library.Id)).Last!.Files));

		await UndoAsync(kura, library.Id);

		Assert.Equal(Unsorted.Order(StringComparer.Ordinal), OnDisk());
	}

	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task A_tidy_whose_every_move_fails_leaves_the_last_tidys_undo_regression_it_replaced_it_with_one_that_put_nothing_back()
	{
		var (kura, library) = await ImportedAsync();
		var first = await TidyAsync(kura, library.Id);
		await KuraApp.Succeeded<LibraryResponse>(await KeepSortedAsync(kura, library.Id, false));
		await kura.Tag(library.Id, (await kura.Images(library.Id)).Single(i => i.FileName == "yae.png").Id, "character:raiden");
		var summary = await TidyOf(kura, library.Id);

		Assert.Equal((1, false), (summary.Plan.Files, summary.Plan.Retrying));

		var failed = await LockedAsync("genshin", () => TidyAsync(kura, library.Id));

		Assert.Equal((1, first.TidiedAt, 6), (failed.UnmovedCount, failed.TidiedAt, (await TidyOf(kura, library.Id)).Last!.Files));

		await UndoAsync(kura, library.Id);

		Assert.Equal(Unsorted.Order(StringComparer.Ordinal), OnDisk());
	}

	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task A_file_kura_couldnt_move_stops_being_listed_once_its_gone_regression_its_count_stayed_after_it_was_deleted()
	{
		var (kura, library) = await ImportedAsync();
		await LockedAsync("genshin/raiden/_lewd", () => TidyAsync(kura, library.Id));
		File.Delete(Path.Combine(LibraryFolder, "genshin/raiden/_lewd/raiden-lewd.png"));

		await KuraApp.Eventually(() => kura.Library(library.Id), l => l.UnmovedCount == 0, "the file forgotten");
		Assert.Empty((await TidyOf(kura, library.Id)).Unmoved);
	}

	[Fact]
	public async Task A_library_cant_be_tidied_until_its_folders_are_imported_regression_a_tidy_before_the_import_let_the_import_move_every_image()
	{
		TestMedia.Image(LibraryFolder, "genshin/hutao/_lewd/hutao.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);

		Assert.Null((await kura.Library(library.Id)).ImportedAt);
		Assert.Contains("haven't been imported", await KuraApp.Refused(await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy", null), HttpStatusCode.Conflict));

		await kura.Import(library.Id, new ImportRequest(null, null, null, null, false));
		await StopAsync(kura);
		var again = Start();
		await again.Indexed(library.Id, 1);

		Assert.NotNull((await again.Library(library.Id)).ImportedAt);
		await TidyAsync(again, library.Id);
		Assert.True(File.Exists(Path.Combine(LibraryFolder, "genshin/hutao/hutao.png")));
	}

	[Fact]
	public async Task Every_import_turns_keep_sorted_off_so_nothing_it_tags_moves_before_a_tidy_regression_an_import_after_a_tidy_moved_every_image_it_changed()
	{
		var (kura, library) = await ImportedAsync();
		await TidyAsync(kura, library.Id);
		var raiden = new FolderGivesRequest([new TypedTagRequest("character:raiden", null)], [], false);

		var imported = await kura.Import(library.Id, Choices with { Folders = [new ImportFolderRequest("_tosort", Inbox), new ImportFolderRequest("genshin/hutao", raiden)] });

		Assert.False(imported.KeepSorted);
		Assert.Equal(Tidied.Order(StringComparer.Ordinal), OnDisk());
		Assert.Equal(2, (await TidyOf(kura, library.Id)).Plan.Files);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task A_library_imported_before_kura_kept_when_it_was_imported_can_still_be_tidied(bool withChoices)
	{
		var (kura, library) = await ImportedAsync();
		await StopAsync(kura);
		string database = Path.Combine(LibraryFolder, Library.KuraFolderName, "library.db");
		using (var db = LibraryDb.Open(database))
		{
			var migrations = db.Database.GetMigrations().ToList();
			db.GetService<IMigrator>().Migrate(migrations[migrations.FindIndex(m => m.EndsWith("_Tidy", StringComparison.Ordinal)) - 1]);
			if (!withChoices)
			{
				db.Database.ExecuteSqlRaw("DELETE FROM import_choice_tag; DELETE FROM import_choice;");
			}
		}

		SqliteConnection.ClearPool(new SqliteConnection(LibraryDb.ConnectionString(database)));
		var again = Start();
		await again.Indexed(library.Id, Unsorted.Length);

		Assert.NotNull((await again.Library(library.Id)).ImportedAt);
		await TidyAsync(again, library.Id);
		Assert.Equal(Tidied.Order(StringComparer.Ordinal), OnDisk());
	}

	[Fact]
	public async Task Keep_sorted_can_be_turned_on_only_once_the_library_is_tidied()
	{
		TestMedia.Image(LibraryFolder, "genshin/hutao/hutao.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);

		Assert.Contains("tidy it first", await KuraApp.Refused(await KeepSortedAsync(kura, library.Id, true), HttpStatusCode.Conflict));

		await kura.Import(library.Id, new ImportRequest(null, null, null, null, false));
		await TidyAsync(kura, library.Id);
		var off = await KuraApp.Succeeded<LibraryResponse>(await KeepSortedAsync(kura, library.Id, false));
		var on = await KuraApp.Succeeded<LibraryResponse>(await KeepSortedAsync(kura, library.Id, true));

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
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		var categories = await kura.CategoryIds(library.Id);

		var nested = await kura.Import(library.Id, new ImportRequest(null, null, null, null, false));
		var apart = await kura.Import(library.Id, new ImportRequest(null, Nested: false, null, null, false));
		await TidyAsync(kura, library.Id);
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
	public async Task An_import_saving_the_folder_levels_and_keeping_the_library_sorted_are_refused_while_a_tidy_runs()
	{
		var (kura, library) = await ImportedAsync(services => services.AddSingleton<Trash, WaitingTrash>());
		var categories = await kura.CategoryIds(library.Id);
		await TidyAsync(kura, library.Id);
		await KuraApp.Succeeded<LibraryResponse>(await KeepSortedAsync(kura, library.Id, false));
		var images = await kura.Images(library.Id);
		await kura.Tag(library.Id, images.Single(i => i.FileName == "yae.png").Id, "character:raiden");
		var trash = (WaitingTrash)kura.Service<Trash>();
		trash.HoldAfter(1);
		Task<HttpResponseMessage> deleting;
		try
		{
			deleting = kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/images/delete", new DeleteImagesRequest([images.Single(i => i.FileName == "new.png").Id]));
			await trash.Holding;
			Assert.Equal(HttpStatusCode.Accepted, (await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy", null)).StatusCode);

			Assert.Contains("tidying", await KuraApp.Refused(await kura.PostImport(library.Id, Choices), HttpStatusCode.Conflict));
			Assert.Contains(
				"tidying",
				await KuraApp.Refused(
					await kura.Client.PutAsJsonAsync(
						$"/api/libraries/{library.Id}/folder-levels",
						new FolderLevelsRequest([categories["series"]], true, categories["artist"]),
						KuraApp.Json),
					HttpStatusCode.Conflict));
			Assert.Contains("tidying", await KuraApp.Refused(await KeepSortedAsync(kura, library.Id, true), HttpStatusCode.Conflict));
		}
		finally
		{
			trash.Release();
		}

		await KuraApp.Succeeded<DeletedImagesResponse>(await deleting);
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Tidying is null, "the library tidied");
		Assert.Contains("genshin/yae.png", OnDisk());
	}

	[Fact]
	public async Task A_restore_is_refused_while_a_tidy_runs_and_one_after_a_tidy_stops_keeping_the_library_sorted_forgets_its_undo_and_finds_its_files_where_they_are()
	{
		var clock = new TestClock(new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero));
		var (kura, library) = await ImportedAsync(services => services.AddSingleton<Trash, WaitingTrash>(), clock);
		clock.Skip(TimeSpan.FromDays(1));
		await KuraApp.Eventually(
			() => kura.Client.GetFromJsonAsync<SnapshotListResponse>($"/api/libraries/{library.Id}/snapshots", KuraApp.Json),
			list => list!.Snapshots.Any(s => s.FileName == "library-2026-06-16.db"),
			"the snapshot after the import");
		var images = await kura.Images(library.Id);
		var trash = (WaitingTrash)kura.Service<Trash>();
		trash.HoldAfter(1);
		Task<HttpResponseMessage> deleting;
		try
		{
			deleting = kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/images/delete", new DeleteImagesRequest([images.Single(i => i.FileName == "new.png").Id]));
			await trash.Holding;
			Assert.Equal(HttpStatusCode.Accepted, (await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy", null)).StatusCode);

			Assert.Contains("tidying", await KuraApp.Refused(await RestoreAsync(kura, library.Id, "library-2026-06-16.db"), HttpStatusCode.Conflict));
		}
		finally
		{
			trash.Release();
		}

		await KuraApp.Succeeded<DeletedImagesResponse>(await deleting);
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Tidying is null && l.KeepSorted, "the library tidied");
		string[] moved = [.. Tidied.Where(path => path != "_tosort/new.png")];
		Assert.Equal(moved, OnDisk());

		var restored = await KuraApp.Succeeded<RestoredSnapshotResponse>(await RestoreAsync(kura, library.Id, "library-2026-06-16.db"));

		Assert.Equal((false, null), (restored.Library.KeepSorted, restored.Library.TidiedAt));
		Assert.Null((await TidyOf(kura, library.Id)).Last);
		await KuraApp.Refused(await KeepSortedAsync(kura, library.Id, true), HttpStatusCode.Conflict);
		await KuraApp.Eventually(() => IndexedAsync(kura, library.Id), paths => paths.SequenceEqual(moved), "the files found where the Tidy moved them");
		Assert.Equal(moved, OnDisk());
		Assert.Equal(0, (await TidyOf(kura, library.Id)).Plan.Files);
	}

	[Fact]
	public async Task A_folder_not_named_after_its_tag_or_an_alias_is_listed_as_renamed_after_the_tag_unless_its_name_is_kept_as_an_alias()
	{
		var (kura, library) = await RenamingAsync();
		var summary = await TidyOf(kura, library.Id);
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
		var kept = await TidyOf(kura, library.Id);

		Assert.Equal(["hatsune miku"], kept.Plan.Renames.Select(rename => rename.From));
		Assert.Equal((2, false), (kept.Plan.Files, kept.Plan.FlattensRatings));

		await TidyAsync(kura, library.Id);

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
		await TidyAsync(kura, library.Id);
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
		int seed = 0;
		foreach (string file in files)
		{
			TestMedia.Image(LibraryFolder, file, ++seed);
		}

		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, files.Length);
		await kura.Import(library.Id, new ImportRequest(null, null, null, null, true));
		await kura.Imply(library.Id, (await kura.FindTag(library.Id, "ff7")).Id, "series:final_fantasy");
		await kura.Imply(library.Id, (await kura.FindTag(library.Id, "ff14")).Id, "series:final_fantasy");
		await kura.Tag(library.Id, (await kura.Images(library.Id)).Single(i => i.FileName == "crossover.png").Id, "series:ff14");

		await TidyAsync(kura, library.Id);

		Assert.Equal(["ff14/yshtola.png", "ff7/cloud.png", "ff7/tifa lockhart/tifa.png", "unsorted/crossover.png"], OnDisk());
	}

	private static readonly string[] RenamingFiles = ["horses/a.png", "horses/agnes tachyon/tachyon.png", "horses/b.png", "hatsune miku/one.png", "hatsune miku/two.png"];

	private async Task<(KuraApp Kura, LibraryResponse Library)> RenamingAsync()
	{
		int seed = 0;
		foreach (string file in RenamingFiles)
		{
			TestMedia.Image(LibraryFolder, file, ++seed);
		}

		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, RenamingFiles.Length);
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

	private async Task<(KuraApp Kura, LibraryResponse Library)> ImportedAsync(Action<IServiceCollection>? services = null, TimeProvider? time = null)
	{
		int seed = 0;
		foreach (string file in Unsorted)
		{
			TestMedia.Image(LibraryFolder, file, ++seed);
		}

		await File.WriteAllTextAsync(Path.Combine(LibraryFolder, "genshin/raiden/bikini set/notes.txt"), "from the artist's page");
		var kura = Start(time: time, services: services);
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, Unsorted.Length);
		await kura.Import(library.Id, Choices);
		await kura.Tag(library.Id, (await kura.Images(library.Id)).Single(i => i.FileName == "yae.png").Id, "character:yae_miko");
		return (kura, library);
	}

	private static Task<HttpResponseMessage> KeepSortedAsync(KuraApp kura, string libraryId, bool keepSorted) =>
		kura.Client.PatchAsJsonAsync($"/api/libraries/{libraryId}", new ChangeLibraryRequest(null, keepSorted), KuraApp.Json);

	private static Task<HttpResponseMessage> RestoreAsync(KuraApp kura, string libraryId, string fileName) =>
		kura.Client.PostAsJsonAsync($"/api/libraries/{libraryId}/snapshots/restore", new RestoreSnapshotRequest(fileName), KuraApp.Json);

	private static async Task<TidyResponse> TidyOf(KuraApp kura, string libraryId) =>
		(await kura.Client.GetFromJsonAsync<TidyResponse>($"/api/libraries/{libraryId}/tidy", KuraApp.Json))!;

	private static async Task<LibraryResponse> TidyAsync(KuraApp kura, string libraryId)
	{
		var response = await kura.Client.PostAsync($"/api/libraries/{libraryId}/tidy", null);
		Assert.True(response.StatusCode == HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync());
		return await KuraApp.Eventually(() => kura.Library(libraryId), library => library.Tidying is null, "the library tidied");
	}

	private static async Task<LibraryResponse> UndoAsync(KuraApp kura, string libraryId)
	{
		Assert.Equal(HttpStatusCode.Accepted, (await kura.Client.PostAsync($"/api/libraries/{libraryId}/tidy/undo", null)).StatusCode);
		return await KuraApp.Eventually(() => kura.Library(libraryId), l => l.Tidying is null && l.TidiedAt is null, "the last Tidy undone");
	}

	[UnsupportedOSPlatform("windows")]
	private async Task<T> LockedAsync<T>(string folder, Func<Task<T>> work)
	{
		string locked = Path.Combine(LibraryFolder, folder);
		File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserExecute);
		try
		{
			return await work();
		}
		finally
		{
			File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		}
	}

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

	private List<string> OnDisk() =>
	[
		.. Directory.GetFiles(LibraryFolder, "*.png", SearchOption.AllDirectories)
			.Select(path => Path.GetRelativePath(LibraryFolder, path))
			.Where(path => !path.StartsWith(Library.KuraFolderName, StringComparison.Ordinal))
			.Order(StringComparer.Ordinal),
	];
}
