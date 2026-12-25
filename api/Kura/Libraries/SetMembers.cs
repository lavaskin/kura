using Kura.Data;
using Kura.Models;
using Microsoft.EntityFrameworkCore;

namespace Kura.Libraries;

public static class SetMembers
{
	public static IOrderedQueryable<Image> InSetOrder(this IQueryable<Image> images, bool backwards = false) => backwards
		? images.OrderByDescending(i => i.SetPosition).ThenByDescending(i => i.ImageId)
		: images.OrderBy(i => i.SetPosition).ThenBy(i => i.ImageId);

	public static async Task<int> NewSetAsync(LibraryDb db, CancellationToken cancellation)
	{
		var created = db.ImageSets.Add(new ImageSet()).Entity;
		await db.SaveChangesAsync(cancellation);
		return created.ImageSetId;
	}

	public static void Place(IReadOnlyList<Image> members, int setId)
	{
		for (int i = 0; i < members.Count; i++)
		{
			members[i].ImageSetId = setId;
			members[i].SetPosition = i;
		}
	}

	public static async Task<IComparer<Image>> ByFileNameAsync(LibraryDb db, IReadOnlyCollection<int> imageIds, CancellationToken cancellation)
	{
		var fileNames = imageIds.Count == 0
			? []
			: await db.Images
				.Where(i => imageIds.Contains(i.ImageId))
				.Select(i => new
				{
					i.ImageId,
					Path = i.Files.Where(f => !f.Missing).OrderBy(f => f.FileId).Select(f => f.Path).FirstOrDefault()
						?? i.Files.OrderBy(f => f.FileId).Select(f => f.Path).FirstOrDefault(),
				})
				.ToDictionaryAsync(i => i.ImageId, i => i.Path is null ? "" : Path.GetFileName(i.Path), cancellation);
		return Comparer<Image>.Create((a, b) =>
		{
			int nameOrder = NaturalOrder.Compare(fileNames[a.ImageId], fileNames[b.ImageId]);
			return nameOrder != 0 ? nameOrder : a.ImageId.CompareTo(b.ImageId);
		});
	}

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

	public static async Task<ILookup<int, FoldedImageResponse>> FoldedBySetAsync(
		this IQueryable<Image> images,
		IReadOnlyCollection<int> setIds,
		CancellationToken cancellation) =>
		setIds.Count == 0
			? Array.Empty<FoldedImageResponse>().ToLookup(i => i.Id)
			: (await images.InSets(setIds)
				.InSetOrder()
				.Select(i => new
				{
					SetId = i.ImageSetId!.Value,
					Image = new FoldedImageResponse(
						i.ImageId,
						i.Sha256,
						Path.GetFileName(i.Files.Where(f => !f.Missing).OrderBy(f => f.FileId).Select(f => f.Path).First())),
				})
				.ToListAsync(cancellation))
				.ToLookup(i => i.SetId, i => i.Image);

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
