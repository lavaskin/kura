using System.Net;
using Kura.Data;
using Kura.Folders;
using Kura.Libraries;
using Kura.Models;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Kura.Tests.Integration;

public sealed class BackgroundFailureTests : LibraryFolderTest
{
	private static readonly ImportRequest Suggested = new(null, null, null, null, false);

	private string Database => Path.Combine(LibraryFolder, Library.KuraFolderName, "library.db");

	[Fact]
	public async Task An_import_whose_batch_fails_says_so_in_the_librarys_status_until_the_next_import_starts()
	{
		TestMedia.Image(LibraryFolder, "genshin/hutao/hutao.png", 1);
		TestMedia.Image(LibraryFolder, "genshin/raiden/raiden.png", 2);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 2);
		Fail("BEFORE INSERT ON image_tag");

		Assert.Equal(HttpStatusCode.Accepted, (await kura.PostImport(library.Id, Suggested)).StatusCode);
		var failed = await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Importing is null && l.ImportError is not null, "the import failed");

		Assert.StartsWith("Couldn't finish importing from folders: ", failed.ImportError);
		Assert.Null(failed.ImportedAt);

		TestMedia.Image(LibraryFolder, "genshin/hutao/later.png", 3);
		var indexed = await kura.Indexed(library.Id, 3);

		Assert.Equal(failed.ImportError, indexed.ImportError);

		StopFailing();
		var imported = await kura.Import(library.Id, Suggested);

		Assert.Null(imported.ImportError);
		Assert.Contains("hutao", (await kura.Details(library.Id, (await kura.Images(library.Id)).Single(i => i.FileName == "hutao.png").Id)).Tags.Select(t => t.Name));
	}

	[Fact]
	public async Task A_pass_of_indexing_that_fails_says_so_until_the_next_pass_which_reads_what_it_didnt_and_try_again_runs_it_again()
	{
		TestMedia.Image(LibraryFolder, "first.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		Fail("BEFORE INSERT ON image");

		TestMedia.Image(LibraryFolder, "second.png", 2);
		var failed = await IndexingFailedAsync(kura, library.Id);

		Assert.StartsWith("Couldn't finish indexing: ", failed.IndexingError);
		Assert.Equal(1, failed.ImageCount);

		StopFailing();
		Assert.Equal(HttpStatusCode.Accepted, (await kura.Client.PostAsync($"/api/libraries/{library.Id}/indexing/retry", null)).StatusCode);
		var retried = await kura.Indexed(library.Id, 2);

		Assert.Null(retried.IndexingError);

		Fail("BEFORE INSERT ON image");
		TestMedia.Image(LibraryFolder, "third.png", 3);
		await IndexingFailedAsync(kura, library.Id);
		StopFailing();
		TestMedia.Image(LibraryFolder, "fourth.png", 4);
		var next = await kura.Indexed(library.Id, 4);

		Assert.Null(next.IndexingError);
	}

	[Fact]
	public async Task A_tidy_whose_moves_fail_says_so_leaving_its_files_where_they_were_until_the_next_tidy_starts()
	{
		TestMedia.Image(LibraryFolder, "genshin/hutao/_lewd/hutao.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		await kura.Import(library.Id, Suggested);
		Fail("BEFORE UPDATE OF Path ON file");

		Assert.Equal(HttpStatusCode.Accepted, (await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy", null)).StatusCode);
		var failed = await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Tidying is null && l.TidyError is not null, "the Tidy failed");

		Assert.StartsWith("Couldn't finish tidying: ", failed.TidyError);
		Assert.Equal((true, true), (failed.KeepSorted, failed.TidiedAt is not null));
		Assert.True(File.Exists(Path.Combine(LibraryFolder, "genshin/hutao/_lewd/hutao.png")));

		StopFailing();
		Assert.Equal(HttpStatusCode.Accepted, (await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy", null)).StatusCode);
		var tidied = await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Tidying is null && l.MovedAt is not null, "the library tidied");

		Assert.Null(tidied.TidyError);
		Assert.True(File.Exists(Path.Combine(LibraryFolder, "genshin/hutao/hutao.png")));
	}

	[Fact]
	public async Task An_undo_whose_moves_fail_says_so_leaving_its_files_in_their_places_until_the_next_undo_starts()
	{
		TestMedia.Image(LibraryFolder, "genshin/hutao/_lewd/hutao.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		await kura.Import(library.Id, Suggested);
		await TidiedAsync(kura, library.Id);
		Fail("BEFORE UPDATE OF Path ON file");

		Assert.Equal(HttpStatusCode.Accepted, (await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy/undo", null)).StatusCode);
		var failed = await TidyFailedAsync(kura, library.Id);

		Assert.StartsWith("Couldn't put every file back: ", failed.TidyError);
		Assert.True(File.Exists(Path.Combine(LibraryFolder, "genshin/hutao/hutao.png")));

		StopFailing();
		Assert.Equal(HttpStatusCode.Accepted, (await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy/undo", null)).StatusCode);
		var undone = await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Tidying is null && l.TidiedAt is null, "the last Tidy undone");

		Assert.Null(undone.TidyError);
		Assert.True(File.Exists(Path.Combine(LibraryFolder, "genshin/hutao/_lewd/hutao.png")));
	}

	[Fact]
	public async Task A_batch_of_keep_sorteds_moves_that_fails_says_so_until_keep_sorted_next_moves_an_image()
	{
		TestMedia.Image(LibraryFolder, "genshin/hutao/hutao.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		await kura.Import(library.Id, Suggested);
		await TidiedAsync(kura, library.Id);
		int image = (await kura.Images(library.Id)).Single().Id;
		Fail("BEFORE UPDATE OF Path ON file");

		await kura.Untag(library.Id, image, (await kura.FindTag(library.Id, "hutao")).Id);
		await kura.Tag(library.Id, image, "character:raiden");
		var failed = await TidyFailedAsync(kura, library.Id);

		Assert.StartsWith("Couldn't move some images into their places: ", failed.TidyError);
		Assert.True(File.Exists(Path.Combine(LibraryFolder, "genshin/hutao/hutao.png")));

		StopFailing();
		await kura.Tag(library.Id, image, "smile");
		await MovedAsync("genshin/raiden/hutao.png");

		Assert.Null((await kura.Library(library.Id)).TidyError);
	}

	[Fact]
	public async Task Keep_sorted_neither_replaces_nor_clears_a_failed_tidys_error_regression_its_failure_replaced_the_tidys_and_its_next_move_cleared_it()
	{
		TestMedia.Image(LibraryFolder, "genshin/hutao/_lewd/hutao.png", 1);
		var logs = new RecordedLogs();
		var kura = Start(services: services => services.AddSingleton<ILoggerProvider>(logs));
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		await kura.Import(library.Id, Suggested);
		Fail("BEFORE UPDATE OF Path ON file");
		Assert.Equal(HttpStatusCode.Accepted, (await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy", null)).StatusCode);
		var failed = await TidyFailedAsync(kura, library.Id);
		int hutao = (await kura.Images(library.Id)).Single().Id;

		await kura.Tag(library.Id, hutao, "smile");
		await KuraApp.Eventually(() => Task.FromResult(logs.Errors<Tidier>()), errors => errors >= 2, "Keep sorted failed after the Tidy");

		Assert.Equal(failed.TidyError, (await kura.Library(library.Id)).TidyError);

		StopFailing();
		await kura.Tag(library.Id, hutao, "hat");
		await MovedAsync("genshin/hutao/hutao.png");

		Assert.Equal(failed.TidyError, (await kura.Library(library.Id)).TidyError);
	}

	[Fact]
	public async Task A_tidy_that_fails_on_a_later_batch_still_records_folders_from_committed_batches_so_undo_removes_them_regression_undo_left_new_folders_behind_empty()
	{
		string source = TestMedia.Image(LibraryFolder, "old_first/img-001.png", 1, 16, 16);
		for (int i = 2; i <= 100; i++)
		{
			File.Copy(source, Path.Combine(LibraryFolder, $"old_first/img-{i:000}.png"));
		}

		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		int imageId = (await kura.ImagesWhen(library.Id, list => list.Count == 1 && list[0].FileCount == 100, "the first 100 copies indexed")).Single().Id;
		Directory.CreateDirectory(Path.Combine(LibraryFolder, "old_second"));
		File.Copy(source, Path.Combine(LibraryFolder, "old_second/img-101.png"));
		await kura.ImagesWhen(library.Id, list => list.Count == 1 && list[0].FileCount == 101, "the 101st copy indexed");
		var empty = new FolderGivesRequest([], [], false);
		await kura.Import(
			library.Id,
			new ImportRequest(
				null,
				null,
				null,
				[new ImportFolderRequest("old_first", empty), new ImportFolderRequest("old_second", empty)],
				false));
		await kura.Tag(library.Id, imageId, "series:genshin");
		await kura.Tag(library.Id, imageId, "character:hutao");
		await kura.ChangeImages(library.Id, new ChangeImagesRequest([imageId], Archived: true, Rating: null));
		Run("CREATE TRIGGER failing BEFORE INSERT ON tidy_move WHEN (SELECT COUNT(*) FROM tidy_move) >= 100 BEGIN SELECT RAISE(ABORT, 'failing on purpose'); END;");

		Assert.Equal(HttpStatusCode.Accepted, (await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy", null)).StatusCode);
		var failed = await TidyFailedAsync(kura, library.Id);

		Assert.StartsWith("Couldn't finish tidying: ", failed.TidyError);
		Assert.True(Directory.Exists(Path.Combine(LibraryFolder, "genshin/hutao")));
		Assert.False(Directory.Exists(Path.Combine(LibraryFolder, "old_first")));
		Assert.True(File.Exists(Path.Combine(LibraryFolder, "old_second/img-101.png")));

		StopFailing();
		Assert.Equal(HttpStatusCode.Accepted, (await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy/undo", null)).StatusCode);
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Tidying is null && l.TidiedAt is null, "the partial Tidy undone");

		Assert.False(Directory.Exists(Path.Combine(LibraryFolder, "genshin")));
		Assert.Equal(100, Directory.GetFiles(Path.Combine(LibraryFolder, "old_first"), "*.png").Length);
		Assert.True(File.Exists(Path.Combine(LibraryFolder, "old_second/img-101.png")));
	}

	private static async Task TidiedAsync(KuraApp kura, string libraryId)
	{
		Assert.Equal(HttpStatusCode.Accepted, (await kura.Client.PostAsync($"/api/libraries/{libraryId}/tidy", null)).StatusCode);
		await KuraApp.Eventually(() => kura.Library(libraryId), l => l.Tidying is null && l.TidiedAt is not null, "the library tidied");
	}

	private static Task<LibraryResponse> TidyFailedAsync(KuraApp kura, string libraryId) =>
		KuraApp.Eventually(() => kura.Library(libraryId), l => l.Tidying is null && l.TidyError is not null, "the tidier failed");

	private Task MovedAsync(string path) =>
		KuraApp.Eventually(() => Task.FromResult(File.Exists(Path.Combine(LibraryFolder, path))), moved => moved, $"a file moved to {path}");

	private static Task<LibraryResponse> IndexingFailedAsync(KuraApp kura, string libraryId) =>
		KuraApp.Eventually(() => kura.Library(libraryId), l => l.Indexing is null && l.IndexingError is not null, "the pass of indexing failed");

	private void Fail(string when) => Run($"CREATE TRIGGER failing {when} BEGIN SELECT RAISE(ABORT, 'failing on purpose'); END;");

	private void StopFailing() => Run("DROP TRIGGER failing;");

	private void Run(string sql)
	{
		using var connection = new SqliteConnection(LibraryDb.ConnectionString(Database));
		connection.Open();
		using var command = connection.CreateCommand();
		command.CommandText = sql;
		command.ExecuteNonQuery();
	}
}
