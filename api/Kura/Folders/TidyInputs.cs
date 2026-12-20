using Kura.Data;
using Microsoft.EntityFrameworkCore;

namespace Kura.Folders;

public sealed record TidyInputs(IReadOnlyList<int> Levels, Places? Places, IReadOnlyList<ArchivedImage> Archived, Func<string, bool> GivesInbox)
{
	public static async Task<TidyInputs> LoadAsync(LibraryDb db, CancellationToken cancellation)
	{
		bool nested = await db.Settings.Select(s => s.NestedLevels).SingleAsync(cancellation);
		var levels = await db.Categories
			.Where(c => c.FolderLevel != null)
			.OrderBy(c => c.FolderLevel)
			.Select(c => c.CategoryId)
			.Take(nested ? 2 : 1)
			.ToListAsync(cancellation);
		if (levels.Count == 0)
		{
			return new TidyInputs(levels, null, [], _ => false);
		}

		var tags = (await db.ImageTags
				.Where(t => t.Image!.Archived && levels.Contains(t.Tag!.CategoryId))
				.Select(t => new { t.ImageId, t.TagId, t.Tag!.CategoryId })
				.ToListAsync(cancellation))
			.ToLookup(t => t.ImageId);
		var files = (await db.Files
				.Where(f => f.ImageId != null && !f.Missing && f.Image!.Archived)
				.OrderBy(f => f.FileId)
				.Select(f => new { ImageId = f.ImageId!.Value, f.FileId, f.Path })
				.ToListAsync(cancellation))
			.GroupBy(f => f.ImageId);
		var names = await db.Tags.Where(t => levels.Contains(t.CategoryId)).ToDictionaryAsync(t => t.TagId, t => t.Name, cancellation);
		var archived = files
			.Select(image => new ArchivedImage(
				image.Key,
				tags[image.Key].Where(t => t.CategoryId == levels[0]).Select(t => t.TagId).ToHashSet(),
				tags[image.Key].Where(t => levels.Count > 1 && t.CategoryId == levels[1]).Select(t => t.TagId).ToHashSet(),
				[.. image.Select(f => new PlacedFile(f.FileId, f.Path))]))
			.ToList();
		var imported = await ImportedFolders.ReadAsync(db, cancellation);
		return new TidyInputs(levels, new Places(archived, names, imported.IsInbox, imported.CanHoldTag, levels.Count > 1), archived, imported.GivesInbox);
	}
}
