using Kura.Data;
using Kura.Http;
using Kura.Libraries;
using Kura.Models;
using Microsoft.EntityFrameworkCore;

namespace Kura.Tags;

public sealed class ImageTagService(LibraryService libraries, TimeProvider time)
{
	public async Task<ImageTagsResponse> AddAsync(string libraryId, int imageId, AddImageTagRequest request, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		await RefuseUnlessImageAsync(db, imageId, cancellation);
		var tags = new LibraryTags(db, time);
		var tag = request.TagId is { } tagId
			? await db.Tags.SingleOrDefaultAsync(t => t.TagId == tagId, cancellation) ?? throw RefusedException.NotFound("Couldn't find that tag.")
			: await tags.FindOrCreateAsync(request.Name, "Couldn't add the tag", cancellation);
		var row = await db.ImageTags.SingleOrDefaultAsync(t => t.ImageId == imageId && t.TagId == tag.TagId, cancellation)
			?? db.ImageTags.Add(new ImageTag { ImageId = imageId, TagId = tag.TagId }).Entity;
		row.Source ??= TagSource.Hand;
		await db.SaveChangesAsync(cancellation);
		await tags.RecomputeImpliedAsync(await tags.GraphAsync(cancellation), [imageId], cancellation);
		await transaction.CommitAsync(cancellation);
		return new ImageTagsResponse(tag.TagId, await tags.OfImageAsync(imageId, cancellation));
	}

	public async Task<ImageTagsResponse> RemoveAsync(string libraryId, int imageId, int tagId, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		await RefuseUnlessImageAsync(db, imageId, cancellation);
		var tags = new LibraryTags(db, time);
		var row = await db.ImageTags.Include(t => t.Tag).SingleOrDefaultAsync(t => t.ImageId == imageId && t.TagId == tagId, cancellation);
		if (row is not null)
		{
			var graph = await tags.GraphAsync(cancellation);
			if (row.Source is null && await ImplyingAsync(db, graph, imageId, tagId, cancellation) is { Count: > 0 } implying)
			{
				throw RefusedException.Conflict(
					$"Couldn't remove {row.Tag!.Name}: {Listed(implying)} {(implying.Count == 1 ? "implies" : "imply")} it.");
			}

			row.Source = null;
			if (!row.Implied)
			{
				db.ImageTags.Remove(row);
			}

			await db.SaveChangesAsync(cancellation);
			await tags.RecomputeImpliedAsync(graph, [imageId], cancellation);
		}

		await transaction.CommitAsync(cancellation);
		return new ImageTagsResponse(tagId, await tags.OfImageAsync(imageId, cancellation));
	}

	private static async Task<IReadOnlyList<string>> ImplyingAsync(LibraryDb db, TagGraph graph, int imageId, int tagId, CancellationToken cancellation)
	{
		var given = await db.ImageTags
			.Where(t => t.ImageId == imageId && t.Source != null)
			.Select(t => new { t.TagId, t.Tag!.Name })
			.ToListAsync(cancellation);
		var implying = graph.Implying(given.Select(g => g.TagId))[tagId].ToHashSet();
		return [.. given.Where(g => implying.Contains(g.TagId)).Select(g => g.Name).Order(StringComparer.Ordinal)];
	}

	private static string Listed(IReadOnlyList<string> names) =>
		names.Count == 1 ? names[0] : $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}";

	private static async Task RefuseUnlessImageAsync(LibraryDb db, int imageId, CancellationToken cancellation)
	{
		if (!await db.Images.AnyAsync(i => i.ImageId == imageId, cancellation))
		{
			throw RefusedException.NotFound("Couldn't find that image.");
		}
	}
}
