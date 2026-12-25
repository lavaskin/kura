using System.Net;
using System.Net.Http.Json;
using System.Runtime.Versioning;
using Kura.Data;
using Kura.Desktop;
using Kura.Models;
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
		var summary = await kura.TidySummary(library.Id);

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

		var tidied = await kura.Tidy(library.Id);

		Assert.Equal((true, true, true), (tidied.KeepSorted, tidied.TidiedAt is not null, tidied.MovedAt is not null));
		Assert.Equal(Tidied.Order(StringComparer.Ordinal), OnDisk());
		Assert.Equal(Tidied.Order(StringComparer.Ordinal), await IndexedAsync(kura, library.Id));
		Assert.True(File.Exists(Path.Combine(LibraryFolder, "genshin/raiden/bikini set/notes.txt")));
		Assert.False(Directory.Exists(Path.Combine(LibraryFolder, "minah")));
		Assert.True(Directory.Exists(Path.Combine(LibraryFolder, "_tosort")));
		var after = await kura.TidySummary(library.Id);
		Assert.Equal((0, 6), (after.Plan.Files, after.Last!.Files));

		int fresh = (await kura.Images(library.Id)).Single(i => i.FileName == "new.png").Id;
		await kura.Tag(library.Id, fresh, "series:genshin");
		await kura.Tag(library.Id, fresh, "character:hutao");
		await kura.ChangeImages(library.Id, new ChangeImagesRequest([fresh], true, null));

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
		await kura.Tidy(library.Id);

		var undone = await UndoAsync(kura, library.Id);

		Assert.False(undone.KeepSorted);
		Assert.Equal(Unsorted.Order(StringComparer.Ordinal), OnDisk());
		Assert.Equal(Unsorted.Order(StringComparer.Ordinal), await IndexedAsync(kura, library.Id));
		Assert.True(Directory.Exists(Path.Combine(LibraryFolder, "genshin/raiden/_lewd")));
		Assert.False(Directory.Exists(Path.Combine(LibraryFolder, "genshin/yae miko")));
		Assert.False(Directory.Exists(Path.Combine(LibraryFolder, "unsorted")));
		Assert.Null((await kura.TidySummary(library.Id)).Last);
		await KuraApp.Refused(await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy/undo", null), HttpStatusCode.NotFound);
		await KuraApp.Refused(await kura.PatchLibrary(library.Id, new ChangeLibraryRequest(null, KeepSorted: true)), HttpStatusCode.Conflict);
	}

	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task Undo_leaves_a_file_it_cant_put_back_where_it_is_rather_than_listing_it_as_one_kura_couldnt_move()
	{
		var (kura, library) = await ImportedAsync();
		await kura.Tidy(library.Id);

		var undone = await LockedAsync("genshin/raiden", () => UndoAsync(kura, library.Id));

		Assert.Equal((0, false), (undone.UnmovedCount, undone.KeepSorted));
		Assert.Empty((await kura.TidySummary(library.Id)).Unmoved);
		Assert.Contains("genshin/raiden/raiden-lewd.png", OnDisk());
		Assert.Contains("minah/minah.png", OnDisk());
	}

	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task A_file_kura_cant_move_stays_where_it_is_and_is_listed_with_why_until_a_tidy_moves_it()
	{
		var (kura, library) = await ImportedAsync();
		var tidied = await LockedAsync("genshin/raiden/_lewd", () => kura.Tidy(library.Id));
		var unmoved = (await kura.TidySummary(library.Id)).Unmoved;

		Assert.Equal(1, tidied.UnmovedCount);
		Assert.Equal(
			[("genshin/raiden/_lewd/raiden-lewd.png", "genshin/raiden", "kura isn't allowed to move it.")],
			unmoved.Select(f => (f.Path, f.To, f.Reason)));
		Assert.Contains("genshin/raiden/_lewd/raiden-lewd.png", OnDisk());
		Assert.Contains("genshin/hutao/hutao (1).png", OnDisk());

		var again = await kura.Tidy(library.Id);

		Assert.Equal(0, again.UnmovedCount);
		Assert.Empty((await kura.TidySummary(library.Id)).Unmoved);
		Assert.Equal(Tidied.Order(StringComparer.Ordinal), OnDisk());
	}

	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task Retrying_the_files_kura_couldnt_move_adds_them_to_the_last_tidys_undo_regression_a_retry_replaced_the_undo_of_the_whole_tidy()
	{
		var (kura, library) = await ImportedAsync();
		var first = await LockedAsync("genshin/raiden/_lewd", () => kura.Tidy(library.Id));
		var retry = await kura.TidySummary(library.Id);

		Assert.Equal((1, true, 5), (retry.Plan.Files, retry.Plan.Retrying, retry.Last!.Files));

		var again = await kura.Tidy(library.Id);

		Assert.Equal((first.TidiedAt, 6), (again.TidiedAt, (await kura.TidySummary(library.Id)).Last!.Files));

		await UndoAsync(kura, library.Id);

		Assert.Equal(Unsorted.Order(StringComparer.Ordinal), OnDisk());
	}

	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task A_tidy_whose_every_move_fails_leaves_the_last_tidys_undo_regression_it_replaced_it_with_one_that_put_nothing_back()
	{
		var (kura, library) = await ImportedAsync();
		var first = await kura.Tidy(library.Id);
		await kura.ChangeLibrary(library.Id, new ChangeLibraryRequest(null, KeepSorted: false));
		await kura.Tag(library.Id, (await kura.Images(library.Id)).Single(i => i.FileName == "yae.png").Id, "character:raiden");
		var summary = await kura.TidySummary(library.Id);

		Assert.Equal((1, false), (summary.Plan.Files, summary.Plan.Retrying));

		var failed = await LockedAsync("genshin", () => kura.Tidy(library.Id));

		Assert.Equal((1, first.TidiedAt, 6), (failed.UnmovedCount, failed.TidiedAt, (await kura.TidySummary(library.Id)).Last!.Files));

		await UndoAsync(kura, library.Id);

		Assert.Equal(Unsorted.Order(StringComparer.Ordinal), OnDisk());
	}

	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task A_file_kura_couldnt_move_stops_being_listed_once_its_gone_regression_its_count_stayed_after_it_was_deleted()
	{
		var (kura, library) = await ImportedAsync();
		await LockedAsync("genshin/raiden/_lewd", () => kura.Tidy(library.Id));
		File.Delete(Path.Combine(LibraryFolder, "genshin/raiden/_lewd/raiden-lewd.png"));

		await KuraApp.Eventually(() => kura.Library(library.Id), l => l.UnmovedCount == 0, "the file forgotten");
		Assert.Empty((await kura.TidySummary(library.Id)).Unmoved);
	}

	[Fact]
	public async Task Every_import_turns_keep_sorted_off_so_nothing_it_tags_moves_before_a_tidy_regression_an_import_after_a_tidy_moved_every_image_it_changed()
	{
		var (kura, library) = await ImportedAsync();
		await kura.Tidy(library.Id);
		var raiden = new FolderGivesRequest([new TypedTagRequest("character:raiden", null)], [], false);

		var imported = await kura.Import(library.Id, Choices with { Folders = [new ImportFolderRequest("_tosort", Inbox), new ImportFolderRequest("genshin/hutao", raiden)] });

		Assert.False(imported.KeepSorted);
		Assert.Equal(2, (await kura.TidySummary(library.Id)).Plan.Files);
	}

	[Theory]
	[InlineData("UPDATE image SET Archived = 0;", false)]
	[InlineData("DELETE FROM import_choice_tag; DELETE FROM import_choice;", true)]
	public async Task A_library_imported_before_kura_kept_when_it_was_imported_can_still_be_tidied_by_its_choices_or_its_archived_images_alone(string sql, bool moves)
	{
		var (kura, library) = await ImportedAsync();
		await StopAsync(kura);
		RollBackBefore("_Tidy", sql);
		var again = Start();
		await again.Indexed(library.Id, Unsorted.Length);

		Assert.NotNull((await again.Library(library.Id)).ImportedAt);
		await again.Tidy(library.Id);
		Assert.Equal((moves ? Tidied : Unsorted).Order(StringComparer.Ordinal), OnDisk());
	}

	[Fact]
	public async Task An_import_saving_the_folder_levels_and_keeping_the_library_sorted_are_refused_while_a_tidy_runs()
	{
		var (kura, library) = await ImportedAsync(services => services.AddSingleton<Trash, WaitingTrash>());
		var categories = await kura.CategoryIds(library.Id);
		await kura.Tidy(library.Id);
		await kura.ChangeLibrary(library.Id, new ChangeLibraryRequest(null, KeepSorted: false));
		await kura.Tag(library.Id, (await kura.Images(library.Id)).Single(i => i.FileName == "yae.png").Id, "character:raiden");

		await TidyHeldUpByADeleteAsync(kura, library.Id, async () =>
		{
			Assert.Contains("tidying", await KuraApp.Refused(await kura.PostImport(library.Id, Choices), HttpStatusCode.Conflict));
			Assert.Contains(
				"tidying",
				await KuraApp.Refused(
					await kura.Client.PutAsJsonAsync(
						$"/api/libraries/{library.Id}/folder-levels",
						new FolderLevelsRequest([categories["series"]], true, categories["artist"]),
						KuraApp.Json),
					HttpStatusCode.Conflict));
			Assert.Contains("tidying", await KuraApp.Refused(await kura.PatchLibrary(library.Id, new ChangeLibraryRequest(null, KeepSorted: true)), HttpStatusCode.Conflict));
		});

		Assert.Contains("genshin/yae.png", OnDisk());
	}

	[Fact]
	public async Task A_restore_is_refused_while_a_tidy_runs_and_one_after_a_tidy_stops_keeping_the_library_sorted_forgets_its_undo_and_finds_its_files_where_they_are()
	{
		var clock = new TestClock(new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero));
		var (kura, library) = await ImportedAsync(services => services.AddSingleton<Trash, WaitingTrash>(), clock);
		clock.Skip(TimeSpan.FromDays(1));
		await KuraApp.Eventually(
			() => kura.Snapshots(library.Id),
			list => list.Snapshots.Any(s => s.FileName == "library-2026-06-16.db"),
			"the snapshot after the import");

		var tidied = await TidyHeldUpByADeleteAsync(kura, library.Id, async () =>
			Assert.Contains("tidying", await KuraApp.Refused(await kura.PostRestoreSnapshot(library.Id, "library-2026-06-16.db"), HttpStatusCode.Conflict)));

		Assert.True(tidied.KeepSorted);
		string[] moved = [.. Tidied.Where(path => path != "_tosort/new.png")];
		Assert.Equal(moved, OnDisk());

		var restored = await kura.RestoreSnapshot(library.Id, "library-2026-06-16.db");

		Assert.Equal((false, null), (restored.Library.KeepSorted, restored.Library.TidiedAt));
		Assert.Null((await kura.TidySummary(library.Id)).Last);
		await KuraApp.Refused(await kura.PatchLibrary(library.Id, new ChangeLibraryRequest(null, KeepSorted: true)), HttpStatusCode.Conflict);
		await KuraApp.Eventually(() => IndexedAsync(kura, library.Id), paths => paths.SequenceEqual(moved), "the files found where the Tidy moved them");
		Assert.Equal(moved, OnDisk());
		Assert.Equal(0, (await kura.TidySummary(library.Id)).Plan.Files);
	}

	private async Task<(KuraApp Kura, LibraryResponse Library)> ImportedAsync(Action<IServiceCollection>? services = null, TimeProvider? time = null)
	{
		MakeImages(Unsorted);

		await File.WriteAllTextAsync(Path.Combine(LibraryFolder, "genshin/raiden/bikini set/notes.txt"), "from the artist's page");
		var kura = Start(time: time, services: services);
		var library = await kura.AddIndexed(LibraryFolder, Unsorted.Length);
		await kura.Import(library.Id, Choices);
		await kura.Tag(library.Id, (await kura.Images(library.Id)).Single(i => i.FileName == "yae.png").Id, "character:yae_miko");
		return (kura, library);
	}

	private static async Task<LibraryResponse> TidyHeldUpByADeleteAsync(KuraApp kura, string libraryId, Func<Task> meanwhile)
	{
		int deleted = (await kura.Images(libraryId)).Single(i => i.FileName == "new.png").Id;
		var trash = (WaitingTrash)kura.Service<Trash>();
		trash.HoldAfter(1);
		Task<DeletedImagesResponse> deleting;
		try
		{
			deleting = kura.DeleteImages(libraryId, [deleted]);
			await trash.Holding;
			Assert.Equal(HttpStatusCode.Accepted, (await kura.Client.PostAsync($"/api/libraries/{libraryId}/tidy", null)).StatusCode);
			await meanwhile();
		}
		finally
		{
			trash.Release();
		}

		await deleting;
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
}
