using Kura.Data;
using Kura.Models;
using Microsoft.EntityFrameworkCore;

namespace Kura.Libraries;

public sealed record ImageNeighbours(ImageResponse? Previous, ImageResponse? Next, int? Remaining);

public sealed class UnfoldedOrder(LibraryDb db, ImageQuery query, IQueryable<Image> shown)
{
	private readonly IQueryable<Image> _tiles = ImageQuery.Folded(shown);

	public async Task<List<(ImageResponse Image, UnfoldedPosition Position)>> ListAsync(
		UnfoldedPosition? start,
		int count,
		CancellationToken cancellation)
	{
		var items = new List<(ImageResponse Image, UnfoldedPosition Position)>();
		if (start is not null)
		{
			int? startSet = await db.Images
				.Where(i => i.ImageId == start.TileId)
				.Select(i => i.ImageSetId)
				.SingleOrDefaultAsync(cancellation);
			if (startSet is { } setId)
			{
				var rest = await shown
					.Where(i => i.ImageSetId == setId && i.SetPosition > start.SetPosition)
					.InSetOrder()
					.Take(count)
					.Select(ImageQuery.Placed)
					.ToListAsync(cancellation);
				items.AddRange(rest.Select(i => (i.Image, start with { SetPosition = i.SetPosition ?? 0 })));
			}
		}

		if (items.Count < count)
		{
			var after = start is null ? _tiles : query.Past(_tiles, start.Tile);
			var tiles = await query.InOrder(after)
				.Take(count - items.Count)
				.Select(ImageQuery.Placed)
				.ToListAsync(cancellation);
			var members = await shown.PlacedBySetAsync(SetMembers.SetIdsOf(tiles), cancellation);
			foreach (var tile in tiles)
			{
				long key = query.PositionOf(tile.Image).Key;
				IEnumerable<PlacedImage> images = tile.SetId is { } setId ? members[setId] : [tile];
				items.AddRange(images.Select(i => (i.Image, new UnfoldedPosition(key, tile.Image.Id, i.SetPosition ?? 0))));
				if (items.Count >= count)
				{
					break;
				}
			}
		}

		return [.. items.Take(count)];
	}

	public async Task<ImageNeighbours> AroundAsync(PlacedImage image, bool countRemaining, CancellationToken cancellation)
	{
		var tile = image.SetId is { } setId
			? await _tiles.Where(i => i.ImageSetId == setId).Select(ImageQuery.Response).SingleOrDefaultAsync(cancellation)
			: null;
		var at = query.PositionOf(tile ?? image.Image);
		int position = image.SetPosition ?? 0;
		var mySet = tile is not null ? shown.Where(i => i.ImageSetId == image.SetId) : null;

		var next = mySet is null
			? null
			: await mySet.Where(i => i.SetPosition > position).InSetOrder().Select(ImageQuery.Response).FirstOrDefaultAsync(cancellation);
		next ??= await query.InOrder(query.Past(_tiles, at)).Select(ImageQuery.Response).FirstOrDefaultAsync(cancellation);

		var previous = mySet is null
			? null
			: await mySet.Where(i => i.SetPosition < position).InSetOrder(backwards: true).Select(ImageQuery.Response).FirstOrDefaultAsync(cancellation);
		previous ??= await LastOfTileBeforeAsync(at, cancellation);

		return new ImageNeighbours(previous, next, countRemaining ? await RemainingAsync(image, at, mySet, position, cancellation) : null);
	}

	private async Task<ImageResponse?> LastOfTileBeforeAsync(ImagePosition at, CancellationToken cancellation)
	{
		var tile = await query.InOrder(query.Past(_tiles, at, backwards: true), backwards: true)
			.Select(ImageQuery.Placed)
			.FirstOrDefaultAsync(cancellation);
		if (tile?.SetId is not { } setId)
		{
			return tile?.Image;
		}

		return await shown
			.Where(i => i.ImageSetId == setId)
			.InSetOrder(backwards: true)
			.Select(ImageQuery.Response)
			.FirstOrDefaultAsync(cancellation) ?? tile.Image;
	}

	private async Task<int> RemainingAsync(
		PlacedImage image,
		ImagePosition at,
		IQueryable<Image>? mySet,
		int position,
		CancellationToken cancellation)
	{
		var tilesAfter = query.Past(_tiles, at);
		var setsAfter = tilesAfter.Where(t => t.ImageSetId != null).Select(t => t.ImageSetId!.Value);
		int loneAfter = await tilesAfter.CountAsync(t => t.ImageSetId == null, cancellation);
		int inSetsAfter = await shown.CountAsync(i => i.ImageSetId != null && setsAfter.Contains(i.ImageSetId.Value), cancellation);
		int restOfMySet = mySet is null ? 0 : await mySet.CountAsync(i => i.SetPosition > position, cancellation);
		int self = await shown.AnyAsync(i => i.ImageId == image.Image.Id, cancellation) ? 1 : 0;
		return self + restOfMySet + loneAfter + inSetsAfter;
	}
}
