using Kura.Data;
using Kura.Http;
using Kura.Models;
using Kura.Search;
using Kura.Tags;
using Microsoft.EntityFrameworkCore;

namespace Kura.Libraries;

public sealed class SetService(LibraryService libraries, TimeProvider time)
{
	private const string TooFew = "Couldn't make a set: choose two images or more.";

	public async Task<ImageSetResponse> MakeAsync(string libraryId, MakeSetRequest request, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);

		var chosenIds = await ChosenInOrderAsync(db, request, cancellation);
		if (chosenIds.Count < 2)
		{
			throw RefusedException.BadRequest(TooFew);
		}

		var chosen = await db.Images
			.Where(i => chosenIds.Contains(i.ImageId))
			.ToDictionaryAsync(i => i.ImageId, cancellation);
		var orderedIds = chosenIds.Where(chosen.ContainsKey).ToList();
		if (orderedIds.Count < 2)
		{
			throw RefusedException.BadRequest(TooFew);
		}

		var existingSetIds = orderedIds
			.Select(id => chosen[id].ImageSetId)
			.Where(id => id != null)
			.Select(id => id!.Value)
			.Distinct()
			.ToList();
		var loose = orderedIds
			.Select(id => chosen[id])
			.Where(i => i.ImageSetId is null)
			.ToList();
		var looseIds = loose.Select(i => i.ImageId).ToList();
		var fileNames = looseIds.Count == 0
			? new Dictionary<int, string>()
			: await db.Images
				.Where(i => looseIds.Contains(i.ImageId))
				.Select(i => new
				{
					i.ImageId,
					Path = i.Files.Where(f => !f.Missing).OrderBy(f => f.FileId).Select(f => f.Path).FirstOrDefault()
						?? i.Files.OrderBy(f => f.FileId).Select(f => f.Path).FirstOrDefault(),
				})
				.ToDictionaryAsync(i => i.ImageId, i => i.Path is null ? "" : Path.GetFileName(i.Path), cancellation);
		loose.Sort((a, b) =>
		{
			int nameOrder = NaturalOrder.Compare(fileNames[a.ImageId], fileNames[b.ImageId]);
			return nameOrder != 0 ? nameOrder : a.ImageId.CompareTo(b.ImageId);
		});

		int targetSetId;
		if (existingSetIds.Count == 0)
		{
			var created = db.ImageSets.Add(new ImageSet()).Entity;
			await db.SaveChangesAsync(cancellation);
			targetSetId = created.ImageSetId;
			for (int i = 0; i < loose.Count; i++)
			{
				loose[i].ImageSetId = targetSetId;
				loose[i].SetPosition = i;
			}

			await db.SaveChangesAsync(cancellation);
		}
		else
		{
			targetSetId = existingSetIds[0];
			var inSets = (await db.Images
				.Where(i => i.ImageSetId != null && existingSetIds.Contains(i.ImageSetId.Value))
				.OrderBy(i => i.SetPosition)
				.ThenBy(i => i.ImageId)
				.ToListAsync(cancellation))
				.ToLookup(i => i.ImageSetId!.Value);
			var members = new List<Image>();
			foreach (int setId in existingSetIds)
			{
				members.AddRange(inSets[setId]);
			}

			members.AddRange(loose);
			for (int i = 0; i < members.Count; i++)
			{
				members[i].ImageSetId = targetSetId;
				members[i].SetPosition = i;
			}

			await db.SaveChangesAsync(cancellation);
			var merged = existingSetIds.Skip(1).ToList();
			if (merged.Count > 0)
			{
				await db.ImageSets.Where(s => merged.Contains(s.ImageSetId)).ExecuteDeleteAsync(cancellation);
			}
		}

		await transaction.CommitAsync(cancellation);
		return await ReadAsync(db, targetSetId, safe: false, cancellation);
	}

	public async Task<ImageSetResponse> MoveAsync(
		string libraryId,
		int setId,
		MoveSetImageRequest request,
		bool safe,
		CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);

		if (!await db.ImageSets.AnyAsync(s => s.ImageSetId == setId, cancellation))
		{
			throw RefusedException.NotFound("Couldn't find that set.");
		}

		var members = await db.Images
			.Where(i => i.ImageSetId == setId)
			.OrderBy(i => i.SetPosition)
			.ThenBy(i => i.ImageId)
			.ToListAsync(cancellation);
		var moving = members.SingleOrDefault(i => i.ImageId == request.ImageId)
			?? throw RefusedException.BadRequest("Couldn't move that image: it isn't in this set.");
		if (request.Before is { } beforeId)
		{
			if (beforeId != request.ImageId)
			{
				if (!members.Any(i => i.ImageId == beforeId))
				{
					throw RefusedException.BadRequest("Couldn't move that image: the image to move it before isn't in this set.");
				}

				members.Remove(moving);
				members.Insert(members.FindIndex(i => i.ImageId == beforeId), moving);
			}
		}
		else
		{
			members.Remove(moving);
			members.Add(moving);
		}

		for (int i = 0; i < members.Count; i++)
		{
			members[i].SetPosition = i;
		}

		await db.SaveChangesAsync(cancellation);
		await transaction.CommitAsync(cancellation);
		return await ReadAsync(db, setId, safe, cancellation);
	}

	public async Task<RemovedFromSetResponse> RemoveAsync(string libraryId, RemoveFromSetRequest request, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);

		var chosen = await ChosenImages.QueryAsync(db, new LibraryTags(db, time), request, "Couldn't remove the images from their sets", cancellation);
		var removing = await chosen.Where(i => i.ImageSetId != null).ToListAsync(cancellation);
		var removedIds = removing.Select(i => i.ImageId).ToList();
		var affectedSetIds = removing.Select(i => i.ImageSetId!.Value).Distinct().ToList();
		foreach (var image in removing)
		{
			image.ImageSetId = null;
			image.SetPosition = null;
		}

		await db.SaveChangesAsync(cancellation);
		var endedSets = await RepairSetsAsync(db, affectedSetIds, cancellation);
		await transaction.CommitAsync(cancellation);

		var images = removedIds.Count == 0
			? []
			: await db.Images
				.Where(i => removedIds.Contains(i.ImageId) && i.Files.Any(f => !f.Missing))
				.Select(ImageQuery.Response)
				.ToListAsync(cancellation);
		return new RemovedFromSetResponse(images, endedSets);
	}

	public static async Task<ImageSetResponse> ReadAsync(LibraryDb db, int setId, bool safe, CancellationToken cancellation)
	{
		var query = db.Images.Where(i => i.ImageSetId == setId && i.Files.Any(f => !f.Missing));
		if (safe && await db.RatingsOnAsync(cancellation))
		{
			query = query.Where(ImageFilters.Safe);
		}

		var images = await query
			.OrderBy(i => i.SetPosition)
			.ThenBy(i => i.ImageId)
			.Select(i => new SetImageResponse(i.ImageId, i.Sha256, i.MediaType))
			.ToListAsync(cancellation);
		return new ImageSetResponse(setId, images);
	}

	public static async Task<List<int>> RepairSetsAsync(LibraryDb db, IReadOnlyCollection<int> setIds, CancellationToken cancellation)
	{
		if (setIds.Count == 0)
		{
			return [];
		}

		var remaining = (await db.Images
			.Where(i => i.ImageSetId != null && setIds.Contains(i.ImageSetId.Value))
			.OrderBy(i => i.SetPosition)
			.ThenBy(i => i.ImageId)
			.ToListAsync(cancellation))
			.ToLookup(i => i.ImageSetId!.Value);
		var ended = new List<int>();
		foreach (int setId in setIds)
		{
			var members = remaining[setId].ToList();
			if (members.Count < 2)
			{
				foreach (var member in members)
				{
					member.ImageSetId = null;
					member.SetPosition = null;
				}

				ended.Add(setId);
			}
			else
			{
				for (int i = 0; i < members.Count; i++)
				{
					members[i].SetPosition = i;
				}
			}
		}

		await db.SaveChangesAsync(cancellation);
		if (ended.Count > 0)
		{
			await db.ImageSets.Where(s => ended.Contains(s.ImageSetId)).ExecuteDeleteAsync(cancellation);
		}

		return ended;
	}

	private async Task<List<int>> ChosenInOrderAsync(LibraryDb db, MakeSetRequest request, CancellationToken cancellation)
	{
		if (request.Matching is { } matching)
		{
			if (request.Ids is not null)
			{
				throw RefusedException.BadRequest("Couldn't make a set: choose them by their ids or by a search, not both.");
			}

			var query = new ImageQuery(matching);
			var shown = await query.ShownAsync(db, new LibraryTags(db, time), cancellation);
			if (request.Through is { } through)
			{
				shown = shown.Where(i => i.ImageId <= through);
			}

			var tiles = ImageQuery.Folded(shown);
			var orderedTiles = await query.InOrder(tiles)
				.Select(i => new { i.ImageId, i.ImageSetId })
				.ToListAsync(cancellation);
			var bySet = (await shown
				.Where(i => i.ImageSetId != null)
				.OrderBy(i => i.SetPosition)
				.ThenBy(i => i.ImageId)
				.Select(i => new { i.ImageId, SetId = i.ImageSetId!.Value })
				.ToListAsync(cancellation))
				.ToLookup(i => i.SetId, i => i.ImageId);
			var ids = new List<int>();
			foreach (var tile in orderedTiles)
			{
				if (tile.ImageSetId is { } setId)
				{
					ids.AddRange(bySet[setId]);
				}
				else
				{
					ids.Add(tile.ImageId);
				}
			}

			return ids;
		}

		if (request.Ids is not { Count: > 0 })
		{
			return [];
		}

		return [.. request.Ids.Distinct()];
	}
}
