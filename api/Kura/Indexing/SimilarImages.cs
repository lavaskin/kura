using System.Linq.Expressions;
using Kura.Data;
using Kura.Libraries;
using Microsoft.EntityFrameworkCore;

namespace Kura.Indexing;

public static class SimilarImages
{
	private const int HashAtOnce = 64;

	public static Expression<Func<SimilarPair, bool>> Shown(int alike)
	{
		int furthest = PerceptualHashes.Furthest(alike);
		return p => p.Distance <= furthest
			&& p.Image!.Files.Any(f => !f.Missing)
		&& p.Other!.Files.Any(f => !f.Missing)
			&& (p.Image.ImageSetId == null || p.Image.ImageSetId != p.Other.ImageSetId);
	}

	public static (string Sha256, string OtherSha256) Ordered(string sha256, string other) =>
		string.CompareOrdinal(sha256, other) < 0 ? (sha256, other) : (other, sha256);

	public static async Task<bool> FindAsync(LibraryDb db, Library library, BackgroundWork work, MediaReader reader, CancellationToken cancellation)
	{
		await HashAsync(db, library, work, reader, cancellation);
		return await CompareAsync(db, work, cancellation);
	}

	private static async Task HashAsync(LibraryDb db, Library library, BackgroundWork work, MediaReader reader, CancellationToken cancellation)
	{
		var unhashed = (await db.Images
				.Where(i => i.PerceptualHash == null)
				.Select(i => new { i.ImageId, i.Sha256 })
				.ToListAsync(cancellation))
			.Where(i => library.Thumbnails.Exists(i.Sha256))
			.ToList();
		foreach (var batch in unhashed.Chunk(HashAtOnce))
		{
			var hashes = await Task.WhenAll(batch.Select(i => work.Run(() => reader.HashOf(library.Thumbnails, i.Sha256), cancellation)));
			await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
			for (int i = 0; i < batch.Length; i++)
			{
				int id = batch[i].ImageId;
				byte[] hash = hashes[i];
				await db.Images
					.Where(image => image.ImageId == id && image.PerceptualHash == null)
					.ExecuteUpdateAsync(set => set.SetProperty(image => image.PerceptualHash, hash), cancellation);
			}

			await transaction.CommitAsync(cancellation);
		}
	}

	private static async Task<bool> CompareAsync(LibraryDb db, BackgroundWork work, CancellationToken cancellation)
	{
		if (!await db.Images.AnyAsync(i => !i.SimilarChecked && i.PerceptualHash != null, cancellation))
		{
			return false;
		}

		var hashed = (await db.Images
				.Where(i => i.PerceptualHash != null)
				.Select(i => new { i.ImageId, i.Sha256, i.PerceptualHash, i.SimilarChecked })
				.ToListAsync(cancellation))
			.Select(i => new Hashed(i.ImageId, i.Sha256, PerceptualHashes.HasDetail(i.PerceptualHash!) ? PerceptualHashes.Words(i.PerceptualHash!) : null, i.SimilarChecked))
			.ToList();
		var dismissed = await DismissedAsync(db, cancellation);
		var checking = hashed.Where(i => !i.Checked).ToList();
		var found = await work.Run(() => Pairs(hashed, checking, dismissed), cancellation);

		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		var ids = checking.Select(i => i.ImageId).ToList();
		var involved = found.SelectMany(p => (int[])[p.ImageId, p.OtherImageId]).Distinct().ToList();
		var still = (await db.Images.Where(i => involved.Contains(i.ImageId)).Select(i => i.ImageId).ToListAsync(cancellation)).ToHashSet();
		var known = (await db.SimilarPairs
				.Where(p => ids.Contains(p.ImageId) || ids.Contains(p.OtherImageId))
				.Select(p => new { p.ImageId, p.OtherImageId })
				.ToListAsync(cancellation))
			.Select(p => (p.ImageId, p.OtherImageId))
			.ToHashSet();
		var sha256s = hashed.ToDictionary(i => i.ImageId, i => i.Sha256);
		var dismissedSince = await DismissedAsync(db, cancellation);
		var adding = found
			.Where(p => still.Contains(p.ImageId) && still.Contains(p.OtherImageId) && !known.Contains((p.ImageId, p.OtherImageId)))
			.Where(p => !dismissedSince.Contains(Ordered(sha256s[p.ImageId], sha256s[p.OtherImageId])))
			.ToList();
		db.SimilarPairs.AddRange(adding);
		await db.SaveChangesAsync(cancellation);
		await db.Images
			.Where(i => ids.Contains(i.ImageId))
			.ExecuteUpdateAsync(set => set.SetProperty(i => i.SimilarChecked, true), cancellation);
		await transaction.CommitAsync(cancellation);
		db.ChangeTracker.Clear();
		return adding.Count > 0;
	}

	private static async Task<HashSet<(string, string)>> DismissedAsync(LibraryDb db, CancellationToken cancellation) =>
		(await db.NotDuplicates.Select(d => new { d.Sha256, d.OtherSha256 }).ToListAsync(cancellation))
			.Select(d => (d.Sha256, d.OtherSha256))
			.ToHashSet();

	private static List<SimilarPair> Pairs(List<Hashed> hashed, List<Hashed> checking, HashSet<(string, string)> dismissed)
	{
		var found = new List<SimilarPair>();
		int furthest = PerceptualHashes.Furthest(PerceptualHashes.LeastAlike);
		var detailed = hashed.Where(i => i.Words is not null).ToList();
		foreach (var image in checking.Where(i => i.Words is not null))
		{
			foreach (var other in detailed)
			{
				if (other.ImageId == image.ImageId || (!other.Checked && other.ImageId < image.ImageId))
				{
					continue;
				}

				int distance = PerceptualHashes.Distance(image.Words!, other.Words!);
				if (distance <= furthest && !dismissed.Contains(Ordered(image.Sha256, other.Sha256)))
				{
					found.Add(new SimilarPair
					{
						ImageId = Math.Min(image.ImageId, other.ImageId),
						OtherImageId = Math.Max(image.ImageId, other.ImageId),
						Distance = distance,
					});
				}
			}
		}

		return found;
	}

	private sealed record Hashed(int ImageId, string Sha256, ulong[]? Words, bool Checked);
}
