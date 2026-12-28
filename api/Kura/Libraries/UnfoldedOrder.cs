using Kura.Data;
using Kura.Models;
using Microsoft.EntityFrameworkCore;

namespace Kura.Libraries;

public sealed record ImageNeighbours(ImageResponse? Previous, ImageResponse? Next, int? Remaining);

public sealed class UnfoldedOrder(ImageQuery query, IQueryable<Image> shown)
{
	private readonly IQueryable<Image> _tiles = ImageQuery.Folded(shown);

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
