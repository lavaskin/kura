using Kura.Data;
using Microsoft.EntityFrameworkCore;

namespace Kura.Folders;

public sealed record TidyInputs(Places? Places, IReadOnlyList<ArchivedImage> Archived, Func<string, bool> GivesInbox)
{
	public static async Task<TidyInputs> LoadAsync(LibraryDb db, CancellationToken cancellation)
	{
		var levels = await PlaceLevels.ReadAsync(db, cancellation);
		if (levels.Count == 0)
		{
			return new TidyInputs(null, [], _ => false);
		}

		var categories = await db.Categories
			.Where(c => levels.Contains(c.CategoryId))
			.ToDictionaryAsync(c => c.CategoryId, c => c.Name, cancellation);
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
		var aliases = (await db.TagAliases
				.Where(a => levels.Contains(a.Tag!.CategoryId))
				.Select(a => new { a.TagId, a.Name })
				.ToListAsync(cancellation))
			.GroupBy(a => a.TagId)
			.ToDictionary(group => group.Key, group => (IReadOnlyList<string>)[.. group.Select(a => a.Name)]);
		var archived = files
			.Select(image => new ArchivedImage(
				image.Key,
				tags[image.Key].Where(t => t.CategoryId == levels[0]).Select(t => t.TagId).ToHashSet(),
				tags[image.Key].Where(t => levels.Count > 1 && t.CategoryId == levels[1]).Select(t => t.TagId).ToHashSet(),
				[.. image.Select(f => new PlacedFile(f.FileId, f.Path))]))
			.ToList();
		var imported = await ImportedFolders.ReadAsync(db, cancellation);
		var places = new Places(archived, names, aliases, imported.IsInbox, imported.CanHoldTag, [.. levels.Select(level => categories[level])]);
		return new TidyInputs(places, archived, imported.GivesInbox);
	}
}
