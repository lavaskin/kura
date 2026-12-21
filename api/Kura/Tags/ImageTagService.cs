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
		var tag = await ToAddAsync(db, tags, request.Name, request.TagId, cancellation);
		var row = await db.ImageTags.SingleOrDefaultAsync(t => t.ImageId == imageId && t.TagId == tag.TagId, cancellation)
			?? db.ImageTags.Add(new ImageTag { ImageId = imageId, TagId = tag.TagId }).Entity;
		row.Source ??= TagSource.Hand;
		await db.SaveChangesAsync(cancellation);
		await tags.RecomputeImpliedAsync(await tags.GraphAsync(cancellation), [imageId], cancellation);
		await transaction.CommitAsync(cancellation);
		library.ImagesChanged([imageId]);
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
		library.ImagesChanged([imageId]);
		return new ImageTagsResponse(tagId, await tags.OfImageAsync(imageId, cancellation));
	}

	public async Task<TaggedImagesResponse> AddToManyAsync(string libraryId, TagImagesRequest request, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		var tags = new LibraryTags(db, time);
		var chosen = await ChosenImages.QueryAsync(db, tags, request, "Couldn't add the tag", cancellation);
		var ids = chosen.Select(i => i.ImageId);
		var imageIds = await ids.OrderBy(id => id).ToListAsync(cancellation);
		if (request.Ids is not null && imageIds.Count == 0)
		{
			throw RefusedException.NotFound("Couldn't find those images.");
		}

		var tag = await ToAddAsync(db, tags, request.Name, request.TagId, cancellation);
		var rows = await db.ImageTags.Where(t => t.TagId == tag.TagId && ids.Contains(t.ImageId)).ToDictionaryAsync(t => t.ImageId, cancellation);
		var given = new List<int>();
		foreach (int imageId in imageIds)
		{
			if (!rows.TryGetValue(imageId, out var row))
			{
				db.ImageTags.Add(new ImageTag { ImageId = imageId, TagId = tag.TagId, Source = TagSource.Hand });
			}
			else if (row.Source is null)
			{
				row.Source = TagSource.Hand;
			}
			else
			{
				continue;
			}

			given.Add(imageId);
		}

		await db.SaveChangesAsync(cancellation);
		if (given.Count > 0)
		{
			await tags.RecomputeImpliedAsync(await tags.GraphAsync(cancellation), given, cancellation);
		}

		await transaction.CommitAsync(cancellation);
		library.ImagesChanged(given);
		return new TaggedImagesResponse(tag.TagId, given);
	}

	public async Task<TaggedImagesResponse> RemoveFromManyAsync(string libraryId, UntagImagesRequest request, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		var tags = new LibraryTags(db, time);
		var chosen = await ChosenImages.QueryAsync(db, tags, request, "Couldn't remove the tag", cancellation);
		if (!await db.Tags.AnyAsync(t => t.TagId == request.TagId, cancellation))
		{
			throw RefusedException.NotFound("Couldn't find that tag.");
		}

		var ids = chosen.Select(i => i.ImageId);
		var rows = await db.ImageTags
			.Where(t => t.TagId == request.TagId && t.Source != null && ids.Contains(t.ImageId))
			.OrderBy(t => t.ImageId)
			.ToListAsync(cancellation);
		foreach (var row in rows)
		{
			row.Source = null;
			if (!row.Implied)
			{
				db.ImageTags.Remove(row);
			}
		}

		await db.SaveChangesAsync(cancellation);
		var taken = rows.Select(r => r.ImageId).ToList();
		if (taken.Count > 0)
		{
			await tags.RecomputeImpliedAsync(await tags.GraphAsync(cancellation), taken, cancellation);
		}

		await transaction.CommitAsync(cancellation);
		library.ImagesChanged(taken);
		return new TaggedImagesResponse(request.TagId, taken);
	}

	private static async Task<Tag> ToAddAsync(LibraryDb db, LibraryTags tags, string? name, int? tagId, CancellationToken cancellation) =>
		tagId is { } id
			? await db.Tags.SingleOrDefaultAsync(t => t.TagId == id, cancellation) ?? throw RefusedException.NotFound("Couldn't find that tag.")
			: await tags.FindOrCreateAsync(name, "Couldn't add the tag", cancellation);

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
