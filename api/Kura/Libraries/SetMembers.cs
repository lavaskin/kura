using Kura.Data;
using Microsoft.EntityFrameworkCore;

namespace Kura.Libraries;

public static class SetMembers
{
	public static IOrderedQueryable<Image> InSetOrder(this IQueryable<Image> images, bool backwards = false) => backwards
		? images.OrderByDescending(i => i.SetPosition).ThenByDescending(i => i.ImageId)
		: images.OrderBy(i => i.SetPosition).ThenBy(i => i.ImageId);

	public static List<int> SetIdsOf(IEnumerable<PlacedImage> images) =>
		[.. images.Where(i => i.SetId != null).Select(i => i.SetId!.Value).Distinct()];

	public static IQueryable<Image> InSets(this IQueryable<Image> images, IReadOnlyCollection<int> setIds) =>
		images.Where(i => i.ImageSetId != null && setIds.Contains(i.ImageSetId.Value));

	public static async Task<ILookup<int, int>> IdsBySetAsync(
		this IQueryable<Image> images,
		IReadOnlyCollection<int> setIds,
		CancellationToken cancellation) =>
		setIds.Count == 0
			? Array.Empty<int>().ToLookup(id => id)
			: (await images.InSets(setIds)
				.InSetOrder()
				.Select(i => new { SetId = i.ImageSetId!.Value, i.ImageId })
				.ToListAsync(cancellation))
				.ToLookup(i => i.SetId, i => i.ImageId);

	public static async Task<ILookup<int, PlacedImage>> PlacedBySetAsync(
		this IQueryable<Image> images,
		IReadOnlyCollection<int> setIds,
		CancellationToken cancellation) =>
		setIds.Count == 0
			? Array.Empty<PlacedImage>().ToLookup(i => i.SetId!.Value)
			: (await images.InSets(setIds)
				.InSetOrder()
				.Select(ImageQuery.Placed)
				.ToListAsync(cancellation))
				.ToLookup(i => i.SetId!.Value);
}
