using Kura.Data;
using Microsoft.EntityFrameworkCore;

namespace Kura.Folders;

public static class PlaceLevels
{
	public static async Task<List<int>> ReadAsync(LibraryDb db, CancellationToken cancellation)
	{
		bool nested = await db.Settings.Select(s => s.NestedLevels).SingleAsync(cancellation);
		return await db.Categories
			.Where(c => c.FolderLevel != null)
			.OrderBy(c => c.FolderLevel)
			.Select(c => c.CategoryId)
			.Take(nested ? 2 : 1)
			.ToListAsync(cancellation);
	}
}
