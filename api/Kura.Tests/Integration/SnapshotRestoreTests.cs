using System.Net;
using System.Net.Http.Json;
using System.Runtime.Versioning;
using System.Text;
using Kura.Data;
using Kura.Libraries;
using Kura.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Kura.Tests.Integration;

public sealed class SnapshotRestoreTests : LibraryFolderTest
{
	private const string NextDay = "library-2026-06-16.db";

	private readonly TestClock _clock = new(new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero));

	private string Backups => Path.Combine(LibraryFolder, ".kura", "backups");

	private string Database => Path.Combine(LibraryFolder, ".kura", "library.db");

	[Fact]
	public async Task Restoring_a_snapshot_brings_back_what_it_had_after_snapshotting_the_database_it_replaces_and_restoring_that_puts_it_back()
	{
		var (kura, library) = await SnapshottedNextDayAsync();
		TestMedia.Image(LibraryFolder, "b.png", 2);
		var images = await kura.ImagesWhen(library.Id, images => images.Count == 2, "the image added since the snapshot");
		await KuraApp.Succeeded<ChangedImagesResponse>(await kura.ChangeImages(library.Id, new ChangeImagesRequest([.. images.Select(i => i.Id)], true, null)));

		var restored = await RestoreAsync(kura, library.Id, NextDay);

		Assert.Equal(LibraryState.Ready, restored.Library.State);
		Assert.NotNull(restored.Library.RestoredAt);
		Assert.Null(restored.MovedAside);
		Assert.StartsWith("library-replaced-", restored.Replaced);
		var inbox = await kura.ImagesWhen(library.Id, images => images.Count == 2 && images.All(i => !i.Archived), "both images back in the inbox");
		Assert.Equal(["a.png", "b.png"], inbox.Select(i => i.FileName).Order(StringComparer.Ordinal));
		var list = await ListSnapshots(kura, library.Id);
		Assert.Contains(list.Snapshots, s => s.FileName == restored.Replaced && s.Kind == SnapshotKind.BeforeRestore);
		Assert.Equal(3, list.BeforeRestoreKept);

		var undone = await RestoreAsync(kura, library.Id, restored.Replaced!);

		Assert.NotEqual(restored.Replaced, undone.Replaced);
		await kura.ImagesWhen(library.Id, images => images.Count == 2 && images.All(i => i.Archived), "both images archived again");
		Assert.Equal(2, (await ListSnapshots(kura, library.Id)).Snapshots.Count(s => s.Kind == SnapshotKind.BeforeRestore));
	}

	[Fact]
	public async Task Four_restores_in_one_second_keep_the_newest_three_snapshots_from_before_a_restore_not_the_first_and_the_last_two()
	{
		var (kura, library) = await SnapshottedNextDayAsync();
		List<string> made = [];
		for (int restore = 0; restore < 4; restore++)
		{
			made.Add((await RestoreAsync(kura, library.Id, NextDay)).Replaced!);
		}

		Assert.Equal(4, made.Distinct().Count());
		var kept = (await ListSnapshots(kura, library.Id)).Snapshots.Where(s => s.Kind == SnapshotKind.BeforeRestore).Select(s => s.FileName);
		Assert.Equal(made.Skip(1).Order(StringComparer.Ordinal), kept.Order(StringComparer.Ordinal));
	}

	[Fact]
	public async Task A_library_whose_database_is_damaged_opens_after_a_restore_which_moves_the_damaged_one_aside()
	{
		var (first, library) = await SnapshottedNextDayAsync();
		await StopAsync(first);
		byte[] damaged = Encoding.UTF8.GetBytes("this was a database once");
		File.WriteAllBytes(Database, damaged);
		var kura = Start(time: _clock);
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l.State == LibraryState.Unavailable, "the library to be unavailable");

		var restored = await RestoreAsync(kura, library.Id, NextDay);

		Assert.Equal(LibraryState.Ready, restored.Library.State);
		Assert.Null(restored.Replaced);
		Assert.Equal(Backups, Path.GetDirectoryName(restored.MovedAside));
		Assert.Equal(damaged, File.ReadAllBytes(restored.MovedAside!));
		Assert.DoesNotContain((await ListSnapshots(kura, library.Id)).Snapshots, s => s.FileName == Path.GetFileName(restored.MovedAside));
		await kura.ImagesWhen(library.Id, images => images.Count == 1, "the image once the library opens");
	}

	[Fact]
	public async Task A_snapshot_thats_damaged_isnt_kuras_was_made_by_a_newer_kura_or_isnt_the_librarys_is_refused_and_nothing_changes()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start(time: _clock);
		var library = await kura.AddLibrary(LibraryFolder);
		int image = (await kura.ImagesWhen(library.Id, images => images.Count == 1, "the image")).Single().Id;
		await KuraApp.Succeeded<ChangedImagesResponse>(await kura.ChangeImages(library.Id, new ChangeImagesRequest([image], true, null)));
		File.WriteAllText(Path.Combine(Backups, "library-2026-01-01.db"), "not a database");
		MakeDatabase(Path.Combine(Backups, "library-2026-01-02.db"), "CREATE TABLE notes (text TEXT)");
		string newer = Path.Combine(Backups, "library-2026-01-03.db");
		File.Copy(Path.Combine(Backups, "library-2026-06-15.db"), newer);
		MakeDatabase(newer, "INSERT INTO __EFMigrationsHistory (MigrationId, ProductVersion) VALUES ('99991231000000_FromANewerKura', '99.0.0')");
		File.WriteAllText(Path.Combine(LibraryFolder, ".kura", "notes.db"), "");

		Assert.Contains("damaged", await Refused(kura, library.Id, "library-2026-01-01.db", HttpStatusCode.Conflict));
		Assert.Contains("isn't a kura", await Refused(kura, library.Id, "library-2026-01-02.db", HttpStatusCode.Conflict));
		Assert.Contains("newer", await Refused(kura, library.Id, "library-2026-01-03.db", HttpStatusCode.Conflict));
		foreach (string notListed in new[] { "library-2026-01-04.db", "../notes.db", "../library.db", Database })
		{
			await Refused(kura, library.Id, notListed, HttpStatusCode.NotFound);
		}

		var plain = await kura.Client.PostAsync(
			$"/api/libraries/{library.Id}/snapshots/restore",
			new StringContent("""{ "fileName": "library-2026-06-15.db" }""", Encoding.UTF8, "text/plain"));
		await KuraApp.Refused(plain, HttpStatusCode.UnsupportedMediaType);

		Assert.True((await kura.Images(library.Id)).Single().Archived);
		Assert.DoesNotContain((await ListSnapshots(kura, library.Id)).Snapshots, s => s.Kind == SnapshotKind.BeforeRestore);
		Assert.False(File.Exists($"{Database}.restoring"));
	}

	[Fact]
	public async Task A_snapshot_from_before_an_upgrade_is_listed_as_one_and_upgraded_again_as_the_library_opens()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var first = Start();
		var library = await first.AddLibrary(LibraryFolder);
		await first.Indexed(library.Id, 1);
		await StopAsync(first);
		string migration = RollBackLastMigration();
		var kura = Start();
		await kura.Indexed(library.Id, 1);
		string before = Snapshots.BeforeMigrationName(migration);

		var listed = await ListSnapshots(kura, library.Id);

		Assert.True(listed.Snapshots.Single(s => s.FileName == before).Upgrades);
		Assert.All(listed.Snapshots.Where(s => s.Kind == SnapshotKind.Daily), s => Assert.False(s.Upgrades));

		var restored = await RestoreAsync(kura, library.Id, before);

		Assert.Equal(LibraryState.Ready, restored.Library.State);
		Assert.Contains(migration, AppliedMigrations(Database));
		await kura.ImagesWhen(library.Id, images => images.Count == 1, "the image once the library opens");
	}

	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task A_failed_snapshot_swap_leaves_keep_sorted_and_the_last_tidy_untouched_regression_failed_restore_forgot_tidy()
	{
		TestMedia.Image(LibraryFolder, "genshin/hutao/_lewd/a.png", 1);
		var kura = Start(time: _clock);
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		await kura.Import(library.Id, new ImportRequest(null, null, null, null, false));
		Assert.Equal(HttpStatusCode.Accepted, (await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy", null)).StatusCode);
		var tidied = await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Tidying is null && l.KeepSorted && l.TidiedAt is not null, "the library tidied");
		var summaryBefore = (await kura.Client.GetFromJsonAsync<TidyResponse>($"/api/libraries/{library.Id}/tidy", KuraApp.Json))!;
		Assert.NotNull(summaryBefore.Last);
		string snapshot = (await ListSnapshots(kura, library.Id)).Snapshots.First().FileName;

		File.SetUnixFileMode(Backups, UnixFileMode.UserRead | UnixFileMode.UserExecute);
		try
		{
			await Refused(kura, library.Id, snapshot, HttpStatusCode.Conflict);
		}
		finally
		{
			File.SetUnixFileMode(Backups, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		}

		var after = await kura.Library(library.Id);
		Assert.Equal(LibraryState.Ready, after.State);
		Assert.True(after.KeepSorted);
		Assert.Equal(tidied.TidiedAt, after.TidiedAt);
		Assert.Null(after.RestoredAt);
		var summaryAfter = (await kura.Client.GetFromJsonAsync<TidyResponse>($"/api/libraries/{library.Id}/tidy", KuraApp.Json))!;
		Assert.Equal(summaryBefore.Last, summaryAfter.Last);
	}

	private static async Task<RestoredSnapshotResponse> RestoreAsync(KuraApp kura, string libraryId, string fileName) =>
		await KuraApp.Succeeded<RestoredSnapshotResponse>(await PostRestore(kura, libraryId, fileName));

	private static async Task<string> Refused(KuraApp kura, string libraryId, string fileName, HttpStatusCode status) =>
		await KuraApp.Refused(await PostRestore(kura, libraryId, fileName), status);

	private static Task<HttpResponseMessage> PostRestore(KuraApp kura, string libraryId, string fileName) =>
		kura.Client.PostAsJsonAsync($"/api/libraries/{libraryId}/snapshots/restore", new RestoreSnapshotRequest(fileName), KuraApp.Json);

	private static async Task<SnapshotListResponse> ListSnapshots(KuraApp kura, string libraryId) =>
		(await kura.Client.GetFromJsonAsync<SnapshotListResponse>($"/api/libraries/{libraryId}/snapshots", KuraApp.Json))!;

	private static void MakeDatabase(string path, string sql)
	{
		using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()))
		{
			connection.Open();
			using var command = connection.CreateCommand();
			command.CommandText = sql;
			command.ExecuteNonQuery();
		}
	}

	private static List<string> AppliedMigrations(string database)
	{
		using var db = LibraryDb.Open(database);
		var applied = db.Database.GetAppliedMigrations().ToList();
		ClearPool(database);
		return applied;
	}

	private static void ClearPool(string database) =>
		SqliteConnection.ClearPool(new SqliteConnection(LibraryDb.ConnectionString(database)));

	private async Task<(KuraApp Kura, LibraryResponse Library)> SnapshottedNextDayAsync()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start(time: _clock);
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		_clock.Skip(TimeSpan.FromDays(1));
		await KuraApp.Eventually(() => ListSnapshots(kura, library.Id), list => list.Snapshots.Any(s => s.FileName == NextDay), "the next day's snapshot");
		return (kura, library);
	}

	private string RollBackLastMigration()
	{
		using var db = LibraryDb.Open(Database);
		string[] migrations = [.. db.Database.GetMigrations()];
		db.GetService<IMigrator>().Migrate(migrations.Length > 1 ? migrations[^2] : Migration.InitialDatabase);
		ClearPool(Database);
		return migrations[^1];
	}
}
