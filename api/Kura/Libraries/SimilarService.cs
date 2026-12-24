using Kura.Data;
using Kura.Http;
using Kura.Indexing;
using Kura.Models;
using Kura.Tags;
using Microsoft.EntityFrameworkCore;

namespace Kura.Libraries;

public sealed class SimilarService(LibraryService libraries, DeletionService deletion, TimeProvider time)
{
	private const string CouldntKeep = "Couldn't keep the image";
	private const string CouldntMark = "Couldn't mark the images as not duplicates";

	public async Task<IReadOnlyList<SimilarResponse>> ListAsync(string libraryId, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await using var transaction = await db.BeginReadTransactionAsync(cancellation);
		var pairs = await db.SimilarPairs
			.Where(SimilarImages.Shown(PerceptualHashes.LeastAlike))
			.OrderBy(p => p.Distance)
			.ThenByDescending(p => p.OtherImageId)
			.ThenByDescending(p => p.ImageId)
			.Select(p => new { p.ImageId, p.OtherImageId, p.Distance })
			.ToListAsync(cancellation);
		if (pairs.Count == 0)
		{
			return [];
		}

		var ids = pairs.SelectMany(p => (int[])[p.ImageId, p.OtherImageId]).Distinct().ToList();
		var images = await db.Images
			.Where(i => ids.Contains(i.ImageId))
			.Select(ImageQuery.Response)
			.ToDictionaryAsync(i => i.Id, cancellation);
		return
		[
			.. pairs
				.Where(p => images.ContainsKey(p.ImageId) && images.ContainsKey(p.OtherImageId))
				.Select(p =>
				{
					var (keep, other) = Suggest(images[p.ImageId], images[p.OtherImageId]);
					return new SimilarResponse([keep, other], keep.Id, PerceptualHashes.Alike(p.Distance));
				}),
		];
	}

	public async Task<KeptSimilarResponse> KeepAsync(string libraryId, KeepSimilarRequest request, CancellationToken cancellation)
	{
		if (request.Keep is not { } keep || request.Delete is not { } delete)
		{
			throw RefusedException.BadRequest($"{CouldntKeep}: choose the image to keep and the one to delete.");
		}

		if (keep == delete)
		{
			throw RefusedException.BadRequest($"{CouldntKeep}: the image to keep and the one to delete are the same image.");
		}

		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		return await library.OneMoveAtATimeAsync(() => KeepAsync(library, keep, delete, cancellation), cancellation);
	}

	public async Task NotDuplicatesAsync(string libraryId, NotDuplicatesRequest request, CancellationToken cancellation)
	{
		var ids = ChosenIds.From(request.Images, CouldntMark);
		if (ids.Count != 2)
		{
			throw RefusedException.BadRequest($"{CouldntMark}: choose two images.");
		}

		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		var hashes = await db.Images
			.Where(i => ids.Contains(i.ImageId) && i.Files.Any(f => !f.Missing))
			.Select(i => i.Sha256)
			.ToListAsync(cancellation);
		if (hashes.Count != 2)
		{
			throw RefusedException.NotFound($"{CouldntMark}: {(hashes.Count == 0 ? "neither of them is" : "one of them isn't")} in this library any more.");
		}

		var (sha256, other) = SimilarImages.Ordered(hashes[0], hashes[1]);
		if (!await db.NotDuplicates.AnyAsync(d => d.Sha256 == sha256 && d.OtherSha256 == other, cancellation))
		{
			db.NotDuplicates.Add(new NotDuplicate { Sha256 = sha256, OtherSha256 = other });
		}

		await db.SaveChangesAsync(cancellation);
		int first = ids.Min();
		int second = ids.Max();
		await db.SimilarPairs
			.Where(p => p.ImageId == first && p.OtherImageId == second)
			.ExecuteDeleteAsync(cancellation);
		await transaction.CommitAsync(cancellation);
		await library.RefreshAsync(db, cancellation);
	}

	private static (ImageResponse Keep, ImageResponse Other) Suggest(ImageResponse image, ImageResponse other)
	{
		var ordered = new[] { image, other }
			.OrderByDescending(i => (long)i.Width * i.Height)
			.ThenByDescending(i => i.Size)
			.ThenBy(i => i.Id)
			.ToList();
		return (ordered[0], ordered[1]);
	}

	private async Task<KeptSimilarResponse> KeepAsync(Library library, int keep, int delete, CancellationToken cancellation)
	{
		List<(int TagId, TagSource Source)> given;
		Rating rating;
		string? otherSource;
		await using (var db = library.OpenDb())
		{
			var images = await db.Images
				.Where(i => (i.ImageId == keep || i.ImageId == delete) && i.Files.Any(f => !f.Missing))
				.Select(i => new { i.ImageId, i.Rating, i.Source })
				.ToDictionaryAsync(i => i.ImageId, cancellation);
			if (!images.ContainsKey(keep))
			{
				throw RefusedException.NotFound($"{CouldntKeep}: it isn't in this library any more.");
			}

			if (!images.TryGetValue(delete, out var other))
			{
				throw RefusedException.NotFound($"{CouldntKeep}: the other image isn't in this library any more.");
			}

			rating = other.Rating;
			otherSource = other.Source;
			given = [.. (await db.ImageTags
					.Where(t => t.ImageId == delete && t.Source != null)
					.Select(t => new { t.TagId, Source = t.Source!.Value })
					.ToListAsync(cancellation))
				.Select(t => (t.TagId, t.Source))];
		}

		await deletion.DeleteUnderMoveLockAsync(library, new DeleteImagesRequest([delete]), cancellation);

		await using var merging = library.OpenDb();
		await using var transaction = await merging.Database.BeginTransactionAsync(CancellationToken.None);
		var tags = new LibraryTags(merging, time);
		var stillTags = given.Select(t => t.TagId).ToList();
		var existing = (await merging.Tags.Where(t => stillTags.Contains(t.TagId)).Select(t => t.TagId).ToListAsync(CancellationToken.None)).ToHashSet();
		foreach (var source in given.Where(t => existing.Contains(t.TagId)).GroupBy(t => t.Source))
		{
			await tags.GiveAsync(new Dictionary<int, IReadOnlySet<int>> { [keep] = source.Select(t => t.TagId).ToHashSet() }, source.Key, CancellationToken.None);
		}

		await merging.Images
			.Where(i => i.ImageId == keep && i.Rating < rating)
			.ExecuteUpdateAsync(set => set.SetProperty(i => i.Rating, rating), CancellationToken.None);
		if (otherSource is not null)
		{
			await merging.Images
				.Where(i => i.ImageId == keep && i.Source == null)
				.ExecuteUpdateAsync(set => set.SetProperty(i => i.Source, otherSource), CancellationToken.None);
		}
		await transaction.CommitAsync(CancellationToken.None);
		await library.RefreshAsync(merging, CancellationToken.None);
		library.ImagesChanged([keep]);
		return new KeptSimilarResponse(keep, delete);
	}
}
