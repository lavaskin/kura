using System.Net.Http.Json;
using System.Runtime.Versioning;
using Kura.Data;
using Kura.Libraries;
using Kura.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Kura.Tests.Integration;

public sealed class SnapshotTests : LibraryFolderTest
{
	private string Backups => Path.Combine(LibraryFolder, ".kura", "backups");

	private string Database => Path.Combine(LibraryFolder, ".kura", "library.db");

	[Fact]
	public async Task A_library_is_snapshotted_for_its_local_date_when_it_opens_and_again_each_day_kura_runs_keeping_the_last_14_listed_newest_first()
	{
		var clock = new TestClock(new DateTimeOffset(2026, 6, 15, 21, 0, 0, TimeSpan.FromHours(-5)));
		Directory.CreateDirectory(Backups);
		foreach (int day in Enumerable.Range(1, 13))
		{
			string older = Path.Combine(Backups, $"library-2026-06-{day:00}.db");
			File.WriteAllBytes(older, []);
			File.SetLastWriteTimeUtc(older, new DateTime(2026, 6, day, 12, 0, 0, DateTimeKind.Utc));
		}

		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start(time: clock);
		var library = await kura.AddLibrary(LibraryFolder);

		var opened = await ListSnapshots(kura, library.Id);
		Assert.Equal(Backups, opened.Folder);
		Assert.Equal(14, opened.Snapshots.Count);
		Assert.Contains(opened.Snapshots, s => s is { FileName: "library-2026-06-15.db", Kind: SnapshotKind.Daily } && s.Size > 0);
		await kura.Indexed(library.Id, 1);

		clock.Skip(TimeSpan.FromDays(1));

		var nextDay = await KuraApp.Eventually(
			() => ListSnapshots(kura, library.Id),
			list => list.Snapshots.Any(s => s.FileName == "library-2026-06-16.db") && list.Snapshots.Count == 14,
			"the next day's snapshot in place of the oldest");
		Assert.Equal(
			[.. new[] { 16, 15 }.Concat(Enumerable.Range(2, 12).Reverse()).Select(day => $"library-2026-06-{day:00}.db")],
			nextDay.Snapshots.Select(s => s.FileName));
		Assert.Equal(1, ImagesIn(Path.Combine(Backups, "library-2026-06-16.db")));
	}

	[Fact]
	public async Task A_daily_snapshot_that_fails_is_listed_until_the_next_days_is_made()
	{
		var clock = new TestClock(new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero));
		Directory.CreateDirectory(Path.GetDirectoryName(Backups)!);
		File.WriteAllBytes(Backups, []);
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start(time: clock);
		var library = await kura.AddLibrary(LibraryFolder);

		var failed = await ListSnapshots(kura, library.Id);
		Assert.Equal(new DateOnly(2026, 6, 15), failed.DailyFailure?.Day);
		Assert.Empty(failed.Snapshots);

		File.Delete(Backups);
		clock.Skip(TimeSpan.FromDays(1));

		var made = await KuraApp.Eventually(() => ListSnapshots(kura, library.Id), list => list.DailyFailure is null, "the failure to clear");
		Assert.Equal(["library-2026-06-16.db"], made.Snapshots.Select(s => s.FileName));
	}

	[Fact]
	public async Task Before_a_migration_upgrades_a_library_its_database_is_snapshotted_keeping_the_last_3()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var first = Start();
		var library = await first.AddLibrary(LibraryFolder);
		await first.Indexed(library.Id, 1);
		await StopAsync(first);
		string migration = RollBackLastMigration();
		string[] older = ["00000000000001_First", "00000000000002_Second", "00000000000003_Third"];
		foreach (string old in older)
		{
			File.WriteAllBytes(Path.Combine(Backups, Snapshots.BeforeMigrationName(old)), []);
		}

		var second = Start();
		await second.Indexed(library.Id, 1);

		var list = await ListSnapshots(second, library.Id);
		Assert.Equal(
			[Snapshots.BeforeMigrationName(older[1]), Snapshots.BeforeMigrationName(older[2]), Snapshots.BeforeMigrationName(migration)],
			list.Snapshots.Where(s => s.Kind == SnapshotKind.BeforeMigration).Select(s => s.FileName).Order(StringComparer.Ordinal));
		Assert.DoesNotContain(migration, AppliedMigrations(Path.Combine(Backups, Snapshots.BeforeMigrationName(migration))));
		Assert.Contains(migration, AppliedMigrations(Database));
	}

	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task A_library_whose_database_cant_be_snapshotted_before_a_migration_isnt_upgraded_still_lists_its_snapshots_and_opens_once_it_can_be()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var first = Start();
		var library = await first.AddLibrary(LibraryFolder);
		await first.Indexed(library.Id, 1);
		await StopAsync(first);
		string migration = RollBackLastMigration();
		File.SetUnixFileMode(Backups, UnixFileMode.UserRead | UnixFileMode.UserExecute);
		KuraApp second;
		try
		{
			second = Start();

			var unavailable = await KuraApp.Eventually(() => second.Library(library.Id), l => l.State == LibraryState.Unavailable, "the library to be unavailable");
			Assert.Contains("snapshot", unavailable.Error);
			var whileUnavailable = await ListSnapshots(second, library.Id);
			Assert.Contains(whileUnavailable.Snapshots, s => s.Kind == SnapshotKind.Daily);
			Assert.DoesNotContain(migration, AppliedMigrations(Database));
		}
		finally
		{
			File.SetUnixFileMode(Backups, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		}

		await second.ImagesWhen(library.Id, images => images.Count == 1, "the image once the library opens");
		Assert.Contains(migration, AppliedMigrations(Database));
		var list = await ListSnapshots(second, library.Id);
		Assert.Contains(list.Snapshots, s => s.FileName == Snapshots.BeforeMigrationName(migration));
	}

	private static async Task<SnapshotListResponse> ListSnapshots(KuraApp kura, string libraryId) =>
		(await kura.Client.GetFromJsonAsync<SnapshotListResponse>($"/api/libraries/{libraryId}/snapshots", KuraApp.Json))!;

	private string RollBackLastMigration()
	{
		using var db = LibraryDb.Open(Database);
		string[] migrations = [.. db.Database.GetMigrations()];
		db.GetService<IMigrator>().Migrate(migrations.Length > 1 ? migrations[^2] : Migration.InitialDatabase);
		ClearPool(Database);
		return migrations[^1];
	}

	private static List<string> AppliedMigrations(string database)
	{
		using var db = LibraryDb.Open(database);
		var applied = db.Database.GetAppliedMigrations().ToList();
		ClearPool(database);
		return applied;
	}

	private static int ImagesIn(string database)
	{
		using var db = LibraryDb.Open(database);
		int count = db.Images.Count();
		ClearPool(database);
		return count;
	}

	private static void ClearPool(string database) =>
		SqliteConnection.ClearPool(new SqliteConnection(LibraryDb.ConnectionString(database)));
}
