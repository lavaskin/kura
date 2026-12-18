using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Kura.Data;

public sealed class LibraryDb(DbContextOptions<LibraryDb> options) : DbContext(options)
{
	public DbSet<Image> Images => Set<Image>();

	public DbSet<LibraryFile> Files => Set<LibraryFile>();

	public static LibraryDb Open(string databasePath) => new(new DbContextOptionsBuilder<LibraryDb>()
		.UseSqlite(ConnectionString(databasePath))
		.Options);

	public static string ConnectionString(string databasePath) => new SqliteConnectionStringBuilder
	{
		DataSource = databasePath,
		ForeignKeys = true,
		DefaultTimeout = 30,
	}.ToString();

	protected override void OnModelCreating(ModelBuilder modelBuilder) =>
		modelBuilder.ApplyConfigurationsFromAssembly(typeof(LibraryDb).Assembly);
}
