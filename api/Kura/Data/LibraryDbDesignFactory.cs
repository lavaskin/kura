using Microsoft.EntityFrameworkCore.Design;

namespace Kura.Data;

public sealed class LibraryDbDesignFactory : IDesignTimeDbContextFactory<LibraryDb>
{
	public LibraryDb CreateDbContext(string[] args) => LibraryDb.Open("library.db");
}
