using Kura.Data;
using Kura.Tags;
using Microsoft.EntityFrameworkCore;

namespace Kura.Folders;

public static class Neighbours
{
	public const int AtLeast = 3;

	public static async Task GiveAsync(LibraryDb db, TimeProvider time, Image image, string filePath, CancellationToken cancellation)
	{
		string folder = LibraryFolders.FolderOf(filePath);
		if (folder == LibraryFolders.Root
			|| !await db.ImageTags.AnyAsync(t => t.Source != null, cancellation) && !await db.Images.AnyAsync(i => i.Rating != Rating.Unrated, cancellation))
		{
			return;
		}

		string from = $"{folder}/";
		string to = $"{folder}0";
		var files = await db.Files.AsNoTracking()
			.Where(f => f.ImageId != null && f.ImageId != image.ImageId && !f.Missing && f.Path.CompareTo(from) >= 0 && f.Path.CompareTo(to) < 0)
			.Select(f => new { f.Path, ImageId = f.ImageId!.Value })
			.ToListAsync(cancellation);
		var ids = files.Where(f => LibraryFolders.IsDirectlyIn(f.Path, folder)).Select(f => f.ImageId).Distinct().ToList();
		if (ids.Count < AtLeast)
		{
			return;
		}

		var shared = await db.ImageTags
			.Where(t => ids.Contains(t.ImageId) && t.Source != null)
			.GroupBy(t => t.TagId)
			.Where(g => g.Count() == ids.Count)
			.Select(g => g.Key)
			.ToListAsync(cancellation);
		var others = await db.Images.Where(i => ids.Contains(i.ImageId)).Select(i => new { i.Rating, i.Archived }).ToListAsync(cancellation);
		if (await db.RatingsOnAsync(cancellation) && image.Rating == Rating.Unrated && others.All(o => o.Rating != Rating.Unrated))
		{
			image.Rating = others.Min(o => o.Rating);
		}

		if (shared.Count > 0)
		{
			image.Archived |= others.All(o => o.Archived);
			var rows = await db.ImageTags.Where(t => t.ImageId == image.ImageId).ToListAsync(cancellation);
			FolderImport.Give(db, image.ImageId, shared.ToHashSet(), rows);
		}

		await db.SaveChangesAsync(cancellation);
		if (shared.Count > 0)
		{
			var tags = new LibraryTags(db, time);
			await tags.RecomputeImpliedAsync(await tags.GraphAsync(cancellation), [image.ImageId], cancellation);
		}
	}
}
