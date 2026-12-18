using Kura.Data;
using Microsoft.EntityFrameworkCore;

namespace Kura.Tests;

public sealed class MigrationTests
{
	[Fact]
	public void The_model_has_no_changes_missing_a_migration()
	{
		using var db = LibraryDb.Open(":memory:");

		Assert.False(
			db.Database.HasPendingModelChanges(),
			"The model has changes that aren't in a migration. Run: dotnet ef migrations add <Name> --project api/Kura");
	}
}
