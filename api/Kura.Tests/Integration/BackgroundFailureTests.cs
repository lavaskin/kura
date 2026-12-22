using System.Net;
using Kura.Data;
using Kura.Libraries;
using Kura.Models;
using Microsoft.Data.Sqlite;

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
		Assert.True(File.Exists(Path.Combine(LibraryFolder, "genshin/hutao/_lewd/hutao.png")));

		StopFailing();
		Assert.Equal(HttpStatusCode.Accepted, (await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy", null)).StatusCode);
		var tidied = await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Tidying is null && l.MovedAt is not null, "the library tidied");

		Assert.Null(tidied.TidyError);
		Assert.True(File.Exists(Path.Combine(LibraryFolder, "genshin/hutao/hutao.png")));
	}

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
