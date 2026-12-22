using System.Text.RegularExpressions;
using Kura.Data;
using Kura.Desktop;
using Kura.Http;
using Kura.Models;
using Kura.Tags;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;

namespace Kura.Libraries;

public sealed record Original(string Path, string ContentType);

public sealed partial class ImageService(LibraryService libraries, FileManager fileManager, TimeProvider time)
{
	private const int PageSize = 100;
	private const int LargestPage = 500;

	private static readonly FileExtensionContentTypeProvider ContentTypes = new();

	public async Task<ImagePageResponse> PageAsync(string libraryId, ImageListRequest list, ImagePageRequest paging, CancellationToken cancellation)
	{
		var query = new ImageQuery(list);
		int take = Math.Clamp(paging.Limit ?? PageSize, 1, LargestPage);
		if (!paging.Fold)
		{
			return await UnfoldedPageAsync(libraryId, query, paging, take, cancellation);
		}

		var from = paging.Cursor is null ? null : query.Read(paging.Cursor) ?? throw RefusedException.Unreadable("cursor");
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();

		var shown = await query.ShownAsync(db, new LibraryTags(db, time), cancellation);
		if (paging.After is { } after)
		{
			shown = shown.Where(i => i.ImageId > after);
		}

		var tiles = ImageQuery.Folded(shown);
		if (from is not null)
		{
			tiles = query.Past(tiles, from);
		}

		var images = await query.InOrder(tiles).Take(take + 1).Select(ImageQuery.Response).ToListAsync(cancellation);
		var page = images.Take(take).ToList();
		page = await WithFoldedSetsAsync(db, shown, page, cancellation);
		return new ImagePageResponse(page, images.Count > take ? query.PositionOf(page[^1]).Token : null);
	}

	private async Task<ImagePageResponse> UnfoldedPageAsync(
		string libraryId,
		ImageQuery query,
		ImagePageRequest paging,
		int take,
		CancellationToken cancellation)
	{
		var from = paging.Cursor is null ? null : query.ReadUnfolded(paging.Cursor) ?? throw RefusedException.Unreadable("cursor");
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();

		var shown = await query.ShownAsync(db, new LibraryTags(db, time), cancellation);
		if (paging.After is { } after)
		{
			shown = shown.Where(i => i.ImageId > after);
		}

		var tiles = ImageQuery.Folded(shown);
		var items = new List<(ImageResponse Image, UnfoldedPosition Position)>();
		if (from is not null)
		{
			int? setId = await db.Images
				.Where(i => i.ImageId == from.RepId)
				.Select(i => i.ImageSetId)
				.SingleOrDefaultAsync(cancellation);
			if (setId is { } sid)
			{
				var rest = await shown
					.Where(i => i.ImageSetId == sid && i.SetPosition > from.SetPosition)
					.OrderBy(i => i.SetPosition)
					.ThenBy(i => i.ImageId)
					.Take(take + 1)
					.Select(ImageQuery.Response)
					.ToListAsync(cancellation);
				if (rest.Count > 0)
				{
					var restIds = rest.Select(r => r.Id).ToList();
					var positions = await db.Images
						.Where(i => restIds.Contains(i.ImageId))
						.ToDictionaryAsync(i => i.ImageId, i => i.SetPosition ?? 0, cancellation);
					foreach (var item in rest)
					{
						items.Add((item, new UnfoldedPosition(from.Key, from.RepId, positions[item.Id])));
					}
				}
			}
		}

		if (items.Count < take + 1)
		{
			int need = take + 1 - items.Count;
			var nextTiles = from is null ? tiles : query.Past(tiles, new ImagePosition(from.Key, from.RepId));
			var fetchedTiles = await query.InOrder(nextTiles).Take(need).Select(ImageQuery.Response).ToListAsync(cancellation);
			var fetchedIds = fetchedTiles.Select(t => t.Id).ToList();
			var tileSets = fetchedIds.Count == 0
				? new Dictionary<int, int>()
				: await db.Images
					.Where(i => fetchedIds.Contains(i.ImageId) && i.ImageSetId != null)
					.ToDictionaryAsync(i => i.ImageId, i => i.ImageSetId!.Value, cancellation);
			var bySet = new Dictionary<int, List<(ImageResponse Image, int Position)>>();
			if (tileSets.Count > 0)
			{
				var setIds = tileSets.Values.Distinct().ToList();
				var members = await shown
					.Where(i => i.ImageSetId != null && setIds.Contains(i.ImageSetId.Value))
					.OrderBy(i => i.SetPosition)
					.ThenBy(i => i.ImageId)
					.Select(ImageQuery.Response)
					.ToListAsync(cancellation);
				var memberIds = members.Select(m => m.Id).ToList();
				var meta = await db.Images
					.Where(i => memberIds.Contains(i.ImageId))
					.ToDictionaryAsync(i => i.ImageId, i => (SetId: i.ImageSetId!.Value, Position: i.SetPosition ?? 0), cancellation);
				bySet = members
					.GroupBy(m => meta[m.Id].SetId)
					.ToDictionary(g => g.Key, g => g.OrderBy(m => meta[m.Id].Position).ThenBy(m => m.Id).Select(m => (m, meta[m.Id].Position)).ToList());
			}

			foreach (var tile in fetchedTiles)
			{
				var tilePos = query.PositionOf(tile);
				if (tileSets.TryGetValue(tile.Id, out int setId) && bySet.TryGetValue(setId, out var members))
				{
					foreach (var (member, position) in members)
					{
						items.Add((member, new UnfoldedPosition(tilePos.Key, tile.Id, position)));
						if (items.Count > take)
						{
							break;
						}
					}
				}
				else
				{
					items.Add((tile, new UnfoldedPosition(tilePos.Key, tile.Id, 0)));
				}

				if (items.Count > take)
				{
					break;
				}
			}
		}

		var page = items.Take(take).Select(x => x.Image).ToList();
		return new ImagePageResponse(page, items.Count > take ? items[take - 1].Position.Token : null);
	}

	private static async Task<List<ImageResponse>> WithFoldedSetsAsync(
		LibraryDb db,
		IQueryable<Image> shown,
		List<ImageResponse> page,
		CancellationToken cancellation)
	{
		if (page.Count == 0)
		{
			return page;
		}

		var pageIds = page.Select(i => i.Id).ToList();
		var tileSets = await db.Images
			.Where(i => pageIds.Contains(i.ImageId) && i.ImageSetId != null)
			.ToDictionaryAsync(i => i.ImageId, i => i.ImageSetId!.Value, cancellation);
		if (tileSets.Count == 0)
		{
			return page;
		}

		var setIds = tileSets.Values.Distinct().ToList();
		var folded = (await shown
			.Where(i => i.ImageSetId != null && setIds.Contains(i.ImageSetId.Value))
			.OrderBy(i => i.SetPosition)
			.ThenBy(i => i.ImageId)
			.Select(i => new { SetId = i.ImageSetId!.Value, i.ImageId })
			.ToListAsync(cancellation))
			.ToLookup(i => i.SetId, i => i.ImageId);
		return [.. page.Select(i => tileSets.TryGetValue(i.Id, out int setId) ? i with { Set = new FoldedSetResponse(setId, [.. folded[setId]]) } : i)];
	}

	public async Task<ImageDetailsResponse> DetailsAsync(
		string libraryId,
		int imageId,
		ImageListRequest list,
		ImageDetailsRequest details,
		CancellationToken cancellation)
	{
		var query = new ImageQuery(list);
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();

		var image = await db.Images
			.Where(i => i.ImageId == imageId && i.Files.Any(f => !f.Missing))
			.Select(ImageQuery.Response)
			.SingleOrDefaultAsync(cancellation) ?? throw RefusedException.NotFound("Couldn't find that image.");
		var setMeta = await db.Images
			.Where(i => i.ImageId == imageId)
			.Select(i => new { i.ImageSetId, i.SetPosition })
			.SingleAsync(cancellation);
		var set = setMeta.ImageSetId is { } setId ? await SetService.ReadAsync(db, setId, list.Safe, cancellation) : null;
		var files = await db.Files
			.Where(f => f.ImageId == imageId)
			.OrderBy(f => f.Missing)
			.ThenBy(f => f.FileId)
			.Select(f => new ImageFileResponse(f.FileId, f.Path, f.Missing))
			.ToListAsync(cancellation);
		var libraryTags = new LibraryTags(db, time);
		var tags = await libraryTags.OfImageAsync(imageId, cancellation);

		var shown = await query.ShownAsync(db, libraryTags, cancellation);
		var tiles = ImageQuery.Folded(shown);
		var tile = setMeta.ImageSetId is { } sid
			? await tiles.Where(i => i.ImageSetId == sid).Select(ImageQuery.Response).SingleOrDefaultAsync(cancellation)
			: null;
		var tilePos = query.PositionOf(tile ?? image);

		ImageResponse? previous;
		ImageResponse? next;
		int? remaining;
		if (details.Fold)
		{
			var after = query.Past(tiles, tilePos);
			next = await query.InOrder(after)
				.Select(ImageQuery.Response)
				.FirstOrDefaultAsync(cancellation);
			previous = await query.InOrder(query.Past(tiles, tilePos, backwards: true), backwards: true)
				.Select(ImageQuery.Response)
				.FirstOrDefaultAsync(cancellation);
			remaining = details.Remaining
				? await after.CountAsync(cancellation)
					+ (tile is not null || (setMeta.ImageSetId is null && await tiles.AnyAsync(i => i.ImageId == imageId, cancellation)) ? 1 : 0)
				: null;
		}
		else
		{
			int pos = setMeta.SetPosition ?? 0;
			next = setMeta.ImageSetId is { } nsid && tile is not null
				? await shown
					.Where(i => i.ImageSetId == nsid && i.SetPosition > pos)
					.OrderBy(i => i.SetPosition)
					.ThenBy(i => i.ImageId)
					.Select(ImageQuery.Response)
					.FirstOrDefaultAsync(cancellation)
				: null;
			next ??= await query.InOrder(query.Past(tiles, tilePos))
				.Select(ImageQuery.Response)
				.FirstOrDefaultAsync(cancellation);

			previous = setMeta.ImageSetId is { } psid && tile is not null
				? await shown
					.Where(i => i.ImageSetId == psid && i.SetPosition < pos)
					.OrderByDescending(i => i.SetPosition)
					.ThenByDescending(i => i.ImageId)
					.Select(ImageQuery.Response)
					.FirstOrDefaultAsync(cancellation)
				: null;
			if (previous is null)
			{
				var prevTile = await query.InOrder(query.Past(tiles, tilePos, backwards: true), backwards: true)
					.Select(ImageQuery.Response)
					.FirstOrDefaultAsync(cancellation);
				if (prevTile is not null)
				{
					int? prevSetId = await db.Images
						.Where(i => i.ImageId == prevTile.Id)
						.Select(i => i.ImageSetId)
						.SingleOrDefaultAsync(cancellation);
					previous = prevSetId is { } prevSid
						? await shown
							.Where(i => i.ImageSetId == prevSid)
							.OrderByDescending(i => i.SetPosition)
							.ThenByDescending(i => i.ImageId)
							.Select(ImageQuery.Response)
							.FirstOrDefaultAsync(cancellation) ?? prevTile
						: prevTile;
				}
			}

			if (details.Remaining)
			{
				var afterTiles = query.Past(tiles, tilePos);
				int afterSingles = await afterTiles.CountAsync(t => t.ImageSetId == null, cancellation);
				var afterSetIds = afterTiles.Where(t => t.ImageSetId != null).Select(t => t.ImageSetId!.Value);
				int afterInSets = await shown.CountAsync(i => i.ImageSetId != null && afterSetIds.Contains(i.ImageSetId.Value), cancellation);
				int restOfMySet = setMeta.ImageSetId is { } rsid && tile is not null
					? await shown.CountAsync(i => i.ImageSetId == rsid && i.SetPosition > pos, cancellation)
					: 0;
				int self = await shown.AnyAsync(i => i.ImageId == imageId, cancellation) ? 1 : 0;
				remaining = self + restOfMySet + afterSingles + afterInSets;
			}
			else
			{
				remaining = null;
			}
		}

		return new ImageDetailsResponse(image, files, tags, previous, next, remaining, set);
	}

	public async Task<Original> OriginalAsync(string libraryId, string sha256, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		string? path = Sha256().IsMatch(sha256)
			? await db.Files
				.Where(f => !f.Missing && f.Image!.Sha256 == sha256)
				.OrderBy(f => f.FileId)
				.Select(f => f.Path)
				.FirstOrDefaultAsync(cancellation)
			: null;
		string full = library.FileOnDisk(path) ?? throw RefusedException.NotFound("Couldn't find that image's file.");
		return new Original(full, ContentTypes.TryGetContentType(full, out string? known) ? known : "application/octet-stream");
	}

	public string ThumbnailPath(string libraryId, string sha256)
	{
		var library = libraries.Find(libraryId);
		string? path = Sha256().IsMatch(sha256) ? library.Thumbnails.PathOf(sha256) : null;
		return path is not null && File.Exists(path) ? path : throw RefusedException.NotFound("Couldn't find that thumbnail.");
	}

	public async Task<ImageCountResponse> CountAsync(string libraryId, ImageListRequest list, int? through, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		var shown = await ChosenImages.QueryAsync(db, new LibraryTags(db, time), new ImageChoiceRequest(null, list, through), "Couldn't count the images", cancellation);
		return new ImageCountResponse(await shown.CountAsync(cancellation));
	}

	public async Task<SelectionResponse> SelectionAsync(string libraryId, ImageChoiceRequest request, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		var tags = new LibraryTags(db, time);
		var chosen = await ChosenImages.QueryAsync(db, tags, request, "Couldn't look at the images", cancellation);
		var kinds = await chosen
			.GroupBy(i => new { i.Archived, i.Rating })
			.Select(g => new { g.Key.Archived, g.Key.Rating, Count = g.Count() })
			.ToListAsync(cancellation);
		var ids = chosen.Select(i => i.ImageId);
		int files = await db.Files.CountAsync(f => !f.Missing && f.ImageId != null && ids.Contains(f.ImageId.Value), cancellation);
		var counts = await db.ImageTags
			.Where(t => ids.Contains(t.ImageId))
			.GroupBy(t => t.TagId)
			.Select(g => new { TagId = g.Key, Count = g.Count(), Given = g.Count(t => t.Source != null), FromFolders = g.Count(t => t.Source == TagSource.Folder) })
			.ToListAsync(cancellation);
		var tagIds = counts.Select(c => c.TagId).ToList();
		var found = await db.Tags
			.Where(t => tagIds.Contains(t.TagId))
			.Select(t => new { t.TagId, t.Name, t.CategoryId })
			.ToDictionaryAsync(t => t.TagId, cancellation);
		var positions = await db.Categories.ToDictionaryAsync(c => c.CategoryId, c => c.Position, cancellation);
		var graph = counts.Any(c => c.Given < c.Count) ? await tags.GraphAsync(cancellation) : new TagGraph([]);
		var implying = graph.Implying(counts.Where(c => c.Given > 0).Select(c => c.TagId));
		int inSet = await chosen.CountAsync(i => i.ImageSetId != null, cancellation);
		int sets = inSet == 0 ? 0 : await chosen.Where(i => i.ImageSetId != null).Select(i => i.ImageSetId!.Value).Distinct().CountAsync(cancellation);
		return new SelectionResponse(
			kinds.Sum(k => k.Count),
			kinds.Where(k => !k.Archived).Sum(k => k.Count),
			kinds.Where(k => k.Archived).Sum(k => k.Count),
			files,
			[.. kinds.GroupBy(k => k.Rating).OrderBy(g => g.Key).Select(g => new RatingCountResponse(g.Key, g.Sum(k => k.Count)))],
			[
				.. counts
					.Select(c => (Counted: c, Tag: found[c.TagId]))
					.OrderBy(t => positions[t.Tag.CategoryId])
					.ThenBy(t => t.Tag.Name, StringComparer.Ordinal)
					.Select(t => new SelectedTagResponse(
						t.Tag.TagId,
						t.Tag.Name,
						t.Tag.CategoryId,
						t.Counted.Count,
						t.Counted.Given,
						t.Counted.FromFolders,
						t.Counted.Given < t.Counted.Count
							? [.. implying[t.Tag.TagId].Select(id => found[id].Name).Order(StringComparer.Ordinal)]
							: [])),
			],
			inSet,
			sets);
	}

	public async Task<ChangedImagesResponse> ChangeAsync(string libraryId, ChangeImagesRequest request, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		var chosen = await ChosenImages.QueryAsync(db, new LibraryTags(db, time), request, "Couldn't change the images", cancellation);
		if (request.Rating is not null && !await db.RatingsOnAsync(cancellation))
		{
			throw RefusedException.Conflict("Couldn't rate the images: ratings are off in this library. Turn them on in its settings.");
		}

		var (archived, rating) = (request.Archived, request.Rating);
		var changing = (await chosen.Select(i => new { i.ImageId, i.Archived, i.Rating }).ToListAsync(cancellation))
			.Where(i => (archived is { } a && i.Archived != a) || (rating is { } r && i.Rating != r))
			.ToList();
		var ids = changing.Select(i => i.ImageId).ToList();
		if (ids.Count > 0)
		{
			await db.Images
				.Where(i => ids.Contains(i.ImageId))
				.ExecuteUpdateAsync(
					set =>
					{
						if (archived is { } a)
						{
							set.SetProperty(i => i.Archived, a);
						}

						if (rating is { } r)
						{
							set.SetProperty(i => i.Rating, r);
						}
					},
					cancellation);
		}

		await transaction.CommitAsync(cancellation);
		if (archived == true)
		{
			library.ImagesChanged(ids);
		}

		return new ChangedImagesResponse([
			.. changing
				.GroupBy(i => (Archived: archived is null ? null : (bool?)i.Archived, Rating: rating is null ? null : (Rating?)i.Rating))
				.OrderBy(g => g.Key.Archived)
				.ThenBy(g => g.Key.Rating)
				.Select(g => new ImagesBeforeResponse([.. g.Select(i => i.ImageId).Order()], g.Key.Archived, g.Key.Rating)),
		]);
	}

	public async Task ShowInFolderAsync(string libraryId, int fileId, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		string? path = await db.Files
			.Where(f => f.FileId == fileId && !f.Missing)
			.Select(f => f.Path)
			.SingleOrDefaultAsync(cancellation);
		string full = library.FileOnDisk(path) ?? throw RefusedException.NotFound("Couldn't find that file.");
		await fileManager.ShowAsync(full);
	}

	[GeneratedRegex("^[0-9a-f]{64}$")]
	private static partial Regex Sha256();
}
