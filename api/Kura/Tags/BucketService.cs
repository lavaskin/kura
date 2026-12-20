using Kura.Data;
using Kura.Http;
using Kura.Libraries;
using Kura.Models;
using Microsoft.EntityFrameworkCore;

namespace Kura.Tags;

public sealed class BucketService(LibraryService libraries, TimeProvider time)
{
	private const int Most = 9;

	public async Task<IReadOnlyList<BucketResponse>> ListAsync(string libraryId, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		return await ListAsync(db, cancellation);
	}

	public async Task<IReadOnlyList<BucketResponse>> AddAsync(string libraryId, AddBucketRequest request, CancellationToken cancellation)
	{
		const string Refusal = "Couldn't add the bucket";
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		var buckets = await db.Buckets.OrderBy(b => b.Position).ToListAsync(cancellation);
		if (buckets.Count >= Most)
		{
			throw RefusedException.Conflict($"{Refusal}: there are {Most} already, one on each number key.");
		}

		var tag = await new LibraryTags(db, time).FindOrCreateAsync(request.Name, Refusal, cancellation);
		int had = buckets.FindIndex(b => b.TagId == tag.TagId);
		if (had >= 0)
		{
			throw RefusedException.Conflict($"{Refusal}: {tag.Name} is on {had + 1} already.");
		}

		db.Buckets.Add(new Bucket { Position = buckets.Count == 0 ? 1 : buckets[^1].Position + 1, TagId = tag.TagId });
		await db.SaveChangesAsync(cancellation);
		await transaction.CommitAsync(cancellation);
		return await ListAsync(db, cancellation);
	}

	public async Task<IReadOnlyList<BucketResponse>> RemoveAsync(string libraryId, int key, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		var bucket = key < 1 ? null : await db.Buckets.OrderBy(b => b.Position).Skip(key - 1).FirstOrDefaultAsync(cancellation);
		if (bucket is null)
		{
			throw RefusedException.NotFound($"Couldn't remove the bucket: there's no bucket on {key}.");
		}

		db.Buckets.Remove(bucket);
		await db.SaveChangesAsync(cancellation);
		return await ListAsync(db, cancellation);
	}

	private async Task<IReadOnlyList<BucketResponse>> ListAsync(LibraryDb db, CancellationToken cancellation)
	{
		var order = await db.Buckets.OrderBy(b => b.Position).Select(b => b.TagId).ToListAsync(cancellation);
		var tags = await new LibraryTags(db, time).Responses(db.Tags.Where(t => order.Contains(t.TagId))).ToDictionaryAsync(t => t.Id, cancellation);
		return [.. order.Select((tagId, index) => new BucketResponse(index + 1, tags[tagId]))];
	}
}
