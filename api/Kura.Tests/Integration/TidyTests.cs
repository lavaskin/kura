using System.Net;
using System.Net.Http.Json;
using System.Runtime.Versioning;
using Kura.Data;
using Kura.Libraries;
using Kura.Models;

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

		Assert.Equal((false, false), (before.KeepSorted, before.TidiedAt is not null));
		Assert.Equal([categories["series"], categories["character"]], summary.Levels);
		Assert.Equal((5, 4), (summary.Plan.Files, summary.Plan.Folders));
		Assert.Equal(["genshin/yae miko", "unsorted"], summary.Plan.NewFolders);
		Assert.Equal(["genshin/hutao/_lewd", "genshin/raiden/_lewd", "minah"], summary.Plan.RemovedFolders);
		Assert.Equal(
			[("genshin/raiden", 2), ("genshin/hutao", 1), ("genshin/yae miko", 1), ("unsorted", 1)],
			summary.Plan.Gaining.Select(f => (f.Path, f.Files)));
		Assert.Equal(5, summary.Plan.Losing.Count);
		Assert.Null(summary.Last);
		Assert.Equal(Unsorted.Order(StringComparer.Ordinal), OnDisk());

		var tidied = await TidyAsync(kura, library.Id);

		Assert.Equal((true, true), (tidied.KeepSorted, tidied.TidiedAt is not null));
		Assert.Equal(Tidied.Order(StringComparer.Ordinal), OnDisk());
		Assert.Equal(Tidied.Order(StringComparer.Ordinal), await IndexedAsync(kura, library.Id));
		Assert.True(File.Exists(Path.Combine(LibraryFolder, "genshin/raiden/bikini set/notes.txt")));
		Assert.False(Directory.Exists(Path.Combine(LibraryFolder, "minah")));
		Assert.True(Directory.Exists(Path.Combine(LibraryFolder, "_tosort")));
		var after = await TidyOf(kura, library.Id);
		Assert.Equal((0, 5), (after.Plan.Files, after.Last!.Files));

		int fresh = (await kura.Images(library.Id)).Single(i => i.FileName == "new.png").Id;
		await kura.Tag(library.Id, fresh, "series:genshin");
		await kura.Tag(library.Id, fresh, "character:hutao");
		Assert.Equal(HttpStatusCode.OK, (await kura.ChangeImages(library.Id, new ChangeImagesRequest([fresh], true, null))).StatusCode);

		await MovedAsync(kura, library.Id, "genshin/hutao/new.png");
		Assert.True(Directory.Exists(Path.Combine(LibraryFolder, "_tosort")));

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
	public async Task A_file_kura_cant_move_stays_where_it_is_and_is_listed_with_why_until_a_tidy_moves_it()
	{
		var (kura, library) = await ImportedAsync();
		string locked = Path.Combine(LibraryFolder, "genshin/raiden/_lewd");
		File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserExecute);
		try
		{
			var tidied = await TidyAsync(kura, library.Id);
			var unmoved = (await TidyOf(kura, library.Id)).Unmoved;

			Assert.Equal(1, tidied.UnmovedCount);
			Assert.Equal(
				[("genshin/raiden/_lewd/raiden-lewd.png", "genshin/raiden", "kura isn't allowed to move it.")],
				unmoved.Select(f => (f.Path, f.To, f.Reason)));
			Assert.True(File.Exists(Path.Combine(locked, "raiden-lewd.png")));
			Assert.Contains("genshin/hutao/hutao (1).png", OnDisk());
		}
		finally
		{
			File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		}

		var again = await TidyAsync(kura, library.Id);

		Assert.Equal(0, again.UnmovedCount);
		Assert.Empty((await TidyOf(kura, library.Id)).Unmoved);
		Assert.Equal(Tidied.Order(StringComparer.Ordinal), OnDisk());
	}

	[Fact]
	public async Task Keeping_a_library_sorted_waits_for_its_first_tidy_and_stops_when_its_folder_levels_change_and_with_none_it_cant_be_tidied()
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

		var relevelled = await kura.Import(library.Id, new ImportRequest(null, Nested: false, null, null, false));

		Assert.False(relevelled.KeepSorted);

		await kura.Import(library.Id, new ImportRequest([], null, null, null, false));

		Assert.Contains("no folder levels", await KuraApp.Refused(await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy", null), HttpStatusCode.Conflict));
	}

	private async Task<(KuraApp Kura, LibraryResponse Library)> ImportedAsync()
	{
		int seed = 0;
		foreach (string file in Unsorted)
		{
			TestMedia.Image(LibraryFolder, file, ++seed);
		}

		await File.WriteAllTextAsync(Path.Combine(LibraryFolder, "genshin/raiden/bikini set/notes.txt"), "from the artist's page");
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, Unsorted.Length);
		await kura.Import(library.Id, Choices);
		await kura.Tag(library.Id, (await kura.Images(library.Id)).Single(i => i.FileName == "yae.png").Id, "character:yae_miko");
		return (kura, library);
	}

	private static Task<HttpResponseMessage> KeepSortedAsync(KuraApp kura, string libraryId, bool keepSorted) =>
		kura.Client.PatchAsJsonAsync($"/api/libraries/{libraryId}", new ChangeLibraryRequest(null, keepSorted), KuraApp.Json);

	private static async Task<TidyResponse> TidyOf(KuraApp kura, string libraryId) =>
		(await kura.Client.GetFromJsonAsync<TidyResponse>($"/api/libraries/{libraryId}/tidy", KuraApp.Json))!;

	private static async Task<LibraryResponse> TidyAsync(KuraApp kura, string libraryId)
	{
		var before = (await kura.Library(libraryId)).TidiedAt;
		var response = await kura.Client.PostAsync($"/api/libraries/{libraryId}/tidy", null);
		Assert.True(response.StatusCode == HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync());
		return await KuraApp.Eventually(
			() => kura.Library(libraryId),
			library => library.Tidying is null && library.TidiedAt is { } at && at != before,
			"the library tidied");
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
