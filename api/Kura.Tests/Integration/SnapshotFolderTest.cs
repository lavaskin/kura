using System.Net.Http.Json;
using Kura.Data;
using Kura.Libraries;
using Kura.Models;
using Microsoft.EntityFrameworkCore;

namespace Kura.Tests.Integration;

public abstract class SnapshotFolderTest : LibraryFolderTest
{
	protected string Backups => Path.Combine(LibraryFolder, Library.KuraFolderName, "backups");

	protected static async Task<SnapshotListResponse> ListSnapshots(KuraApp kura, string libraryId) =>
		(await kura.Client.GetFromJsonAsync<SnapshotListResponse>($"/api/libraries/{libraryId}/snapshots", KuraApp.Json))!;

	protected string RollBackLastMigration()
	{
		string last;
		using (var db = LibraryDb.Open(Database))
		{
			last = db.Database.GetMigrations().Last();
		}

		RollBackBefore(last);
		return last;
	}

	protected static List<string> AppliedMigrations(string database)
	{
		using var db = LibraryDb.Open(database);
		var applied = db.Database.GetAppliedMigrations().ToList();
		ClearPool(database);
		return applied;
	}
}
