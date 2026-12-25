using Kura.Data;
using Kura.Http;
using Kura.Models;
using Kura.Tags;
using Microsoft.EntityFrameworkCore;

namespace Kura.Libraries;

public sealed class DeletionService(LibraryService libraries, LibraryTrash trash, TimeProvider time, ILogger<DeletionService> logger)
{
	public async Task<DeletedImagesResponse> DeleteAsync(string libraryId, DeleteImagesRequest request, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		return await library.OneMoveAtATimeAsync(() => DeleteUnderMoveLockAsync(library, request, cancellation), cancellation);
	}

	public async Task<RestoreImagesResponse> RestoreAsync(string libraryId, RestoreImagesRequest request, CancellationToken cancellation)
	{
		var ids = ChosenIds.From(request.Ids, "Couldn't bring the images back");
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		return await library.OneMoveAtATimeAsync(() => RestoreAsync(library, ids, cancellation), cancellation);
	}

	public async Task<DeletedImagesResponse> DeleteUnderMoveLockAsync(Library library, DeleteImagesRequest request, CancellationToken cancellation)
	{
		await using var db = library.OpenDb();
		var chosen = await ChosenImages.QueryAsync(db, new LibraryTags(db, time), request, "Couldn't delete the images", cancellation);
		var images = await chosen
			.Include(i => i.Files)
			.ToListAsync(cancellation);
		var ids = images.Select(i => i.ImageId).ToList();
		var hashes = images.Select(i => i.Sha256).ToList();
		var remembered = await db.DeletedImages
			.Where(d => hashes.Contains(d.Sha256))
			.ToDictionaryAsync(d => d.Sha256, cancellation);
		var given = (await db.ImageTags
			.Where(t => ids.Contains(t.ImageId) && t.Source != null)
			.Select(t => new { t.ImageId, t.TagId, Source = t.Source!.Value })
			.ToListAsync(cancellation))
			.ToLookup(t => t.ImageId, t => new GivenTag(t.TagId, t.Source));

		var lookups = await db.DanbooruLookups.AsNoTracking().Where(l => ids.Contains(l.ImageId)).ToDictionaryAsync(l => l.ImageId, cancellation);
		var suggestions = (await db.Suggestions.AsNoTracking().Where(s => ids.Contains(s.ImageId)).ToListAsync(cancellation)).ToLookup(s => s.ImageId);

		var now = time.GetUtcNow().UtcDateTime;
		var deleted = new List<TrashedImage>();
		var moved = new List<TrashedFile>();
		var problems = new List<TrashProblem>();
		int kept = 0;
		foreach (var image in images)
		{
			var trashed = new List<TrashedFile>();
			bool all = TrashFiles(library, image.Files.Where(f => !f.Missing), problems, trashed);
			moved.AddRange(trashed);
			if (!all)
			{
				kept++;
				continue;
			}

			DateTime? deletedBeforeAt = null;
			var row = (Image)db.Entry(image).CurrentValues.ToObject();
			db.Files.RemoveRange(image.Files);
			db.Images.Remove(image);
			if (remembered.TryGetValue(image.Sha256, out var before))
			{
				deletedBeforeAt = before.DateDeleted;
				before.DateDeleted = now;
			}
			else
			{
				db.DeletedImages.Add(new DeletedImage { Sha256 = image.Sha256, DateDeleted = now });
			}

			deleted.Add(new TrashedImage(row, trashed, [.. given[image.ImageId]], deletedBeforeAt, null)
			{
				Lookup = lookups.GetValueOrDefault(image.ImageId),
				Suggestions = [.. suggestions[image.ImageId]],
			});
		}

		List<int> endedSets;
		try
		{
			await using var transaction = await db.Database.BeginTransactionAsync(CancellationToken.None);
			var deletedIds = deleted.Select(image => image.Image.ImageId).ToList();
			var inSets = await db.Images
				.Where(i => deletedIds.Contains(i.ImageId) && i.ImageSetId != null)
				.ToDictionaryAsync(i => i.ImageId, i => i.ImageSetId!.Value, CancellationToken.None);
			List<int> affectedSets = [.. inSets.Values.Distinct()];
			var setImages = await db.Images.IdsBySetAsync(affectedSets, CancellationToken.None);
			deleted = [.. deleted.Select(image => inSets.TryGetValue(image.Image.ImageId, out int setId)
				? image with { Set = new TrashedSet(setId, [.. setImages[setId]]) }
				: image)];
			await db.SaveChangesAsync(CancellationToken.None);
			endedSets = await SetService.RepairSetsAsync(db, affectedSets, CancellationToken.None);
			await transaction.CommitAsync(CancellationToken.None);
		}
		catch
		{
			foreach (var file in moved)
			{
				if (trash.Restore(library, file.Path, file.Trashed) is { } problem)
				{
					logger.LogError(problem.Problem, "Couldn't put {Path} back from the trash after saving its delete failed", file.Path);
				}
			}

			throw;
		}
		await library.RefreshAsync(db, CancellationToken.None);
		int forgotten = Math.Max(0, deleted.Count - RecentlyDeleted.Kept);
		foreach (var image in deleted.Skip(forgotten))
		{
			library.RecentlyDeleted.Remember(image with { Thumbnail = ReadThumbnail(library, image.Image.Sha256) });
		}

		foreach (var image in deleted)
		{
			DeleteThumbnail(library, image.Image.Sha256);
		}

		if (kept > 0 && deleted.Count == 0)
		{
			throw LibraryTrash.CouldntDelete("image", kept, images.Count, problems);
		}

		return new DeletedImagesResponse(
			[.. deleted.Select(image => image.Image.ImageId).Order()],
			kept > 0 ? LibraryTrash.WhyNotDeleted("image", kept, images.Count, problems) : null,
			endedSets);
	}

	private async Task<RestoreImagesResponse> RestoreAsync(Library library, List<int> ids, CancellationToken cancellation)
	{
		var trashed = ids.Select(library.RecentlyDeleted.Find).ToList();
		if (trashed.Contains(null))
		{
			var (which, whose) = ids.Count == 1 ? ("the image", "its") : ("the images", "their");
			throw RefusedException.NotFound(
				$"Couldn't bring {which} back: kura only remembers the last {RecentlyDeleted.Kept} images deleted, until it restarts. Look for {whose} files in the trash.");
		}

		var refusals = new List<string>();
		var left = new List<TrashProblem>();
		try
		{
			foreach (var image in trashed)
			{
				var restored = await RestoreOneAsync(library, image!, cancellation);
				if (restored.Refusal is { } refusal)
				{
					refusals.Add(refusal);
				}

				left.AddRange(restored.Left);
			}
		}
		finally
		{
			await using var db = library.OpenDb();
			await library.RefreshAsync(db, CancellationToken.None);
			library.ImagesChanged(ids);
		}

		if (refusals.Count > 0)
		{
			throw RefusedException.Conflict($"Couldn't bring {LibraryTrash.Which("image", refusals.Count, ids.Count)} back: {refusals[0]}");
		}

		return new RestoreImagesResponse(left.Count == 0 ? null : LibraryTrash.BroughtBackWithout(ids.Count, left));
	}

	private async Task<Restored> RestoreOneAsync(Library library, TrashedImage trashed, CancellationToken cancellation)
	{
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		if (await db.Images.AnyAsync(i => i.Sha256 == trashed.Image.Sha256 || i.ImageId == trashed.Image.ImageId, cancellation))
		{
			return new Restored("an image with the same contents is in the library again.", []);
		}

		var tagIds = trashed.Tags.Select(t => t.TagId).ToList();
		var stillTags = await db.Tags.Where(t => tagIds.Contains(t.TagId)).Select(t => t.TagId).ToListAsync(cancellation);
		var suggestedTagIds = (trashed.Suggestions ?? []).Select(s => s.SuggestedTagId).ToList();
		HashSet<int> stillSuggestedTags = suggestedTagIds.Count == 0
			? []
			: await db.SuggestedTags.Where(s => suggestedTagIds.Contains(s.SuggestedTagId)).Select(s => s.SuggestedTagId).ToHashSetAsync(cancellation);
		var deletedBefore = await db.DeletedImages.SingleOrDefaultAsync(d => d.Sha256 == trashed.Image.Sha256, cancellation);
		var graph = await new LibraryTags(db, time).GraphAsync(cancellation);
		var paths = trashed.Files.Select(f => f.Path).ToList();
		var stale = await db.Files.Where(f => paths.Contains(f.Path)).ToDictionaryAsync(f => f.Path, StringComparer.Ordinal, cancellation);

		var copy = (Image)db.Entry(trashed.Image).CurrentValues.ToObject();
		copy.ImageSetId = null;
		copy.SetPosition = null;
		copy.SimilarChecked = false;
		var image = db.Images.Add(copy).Entity;
		var back = new List<TrashedFile>();
		var left = new List<TrashProblem>();
		foreach (var file in trashed.Files)
		{
			if (trash.Restore(library, file.Path, file.Trashed) is { } couldnt)
			{
				left.Add(couldnt);
				continue;
			}

			back.Add(file);
			var row = stale.GetValueOrDefault(file.Path) ?? db.Files.Add(new LibraryFile { Path = file.Path }).Entity;
			row.Image = image;
			row.Size = file.Size;
			row.DateModified = file.DateModified;
			row.Missing = false;
			row.Problem = null;
			row.Ignored = false;
		}

		if (back.Count == 0)
		{
			return new Restored(left.Count == 0 ? "its files weren't moved to the trash." : LibraryTrash.WhyNotBack(left[0]), []);
		}

		try
		{
			db.ImageTags.AddRange(trashed.Tags
				.Where(t => stillTags.Contains(t.TagId))
				.Select(t => new ImageTag { Image = image, TagId = t.TagId, Source = t.Source }));
			if (trashed.Lookup is { } lookup)
			{
				db.DanbooruLookups.Add((DanbooruLookup)db.Entry(lookup).CurrentValues.ToObject());
				db.Suggestions.AddRange((trashed.Suggestions ?? [])
					.Where(s => stillSuggestedTags.Contains(s.SuggestedTagId))
					.Select(s => new Suggestion { ImageId = s.ImageId, SuggestedTagId = s.SuggestedTagId, Dismissed = s.Dismissed }));
			}

			if (deletedBefore is not null && trashed.DeletedBeforeAt is { } before)
			{
				deletedBefore.DateDeleted = before;
			}
			else if (deletedBefore is not null)
			{
				db.DeletedImages.Remove(deletedBefore);
			}

			await db.SaveChangesAsync(CancellationToken.None);
			if (trashed.Set is { } set)
			{
				await RejoinSetAsync(db, image, set);
			}

			await new LibraryTags(db, time).RecomputeImpliedAsync(graph, [image.ImageId], CancellationToken.None);
			await transaction.CommitAsync(CancellationToken.None);
		}
		catch
		{
			library.RecentlyDeleted.Remember(trashed with { Files = TrashAgain(library, trashed.Files, back) });
			throw;
		}

		if (trashed.Thumbnail is { } thumbnail)
		{
			RestoreThumbnail(library, trashed.Image.Sha256, thumbnail);
		}

		library.RecentlyDeleted.Forget(trashed.Image.ImageId);
		return new Restored(null, left);
	}

	private static async Task RejoinSetAsync(LibraryDb db, Image image, TrashedSet set)
	{
		List<Image> members;
		if (await db.ImageSets.AnyAsync(s => s.ImageSetId == set.Id, CancellationToken.None))
		{
			members = await db.Images.Where(i => i.ImageSetId == set.Id).InSetOrder().ToListAsync(CancellationToken.None);
		}
		else
		{
			var wasIn = set.ImageIds.Where(id => id != image.ImageId).ToList();
			members = [.. (await db.Images
				.Where(i => wasIn.Contains(i.ImageId) && i.ImageSetId == null)
				.ToListAsync(CancellationToken.None))
				.OrderBy(i => wasIn.IndexOf(i.ImageId))];
			if (members.Count == 0)
			{
				return;
			}

			db.ImageSets.Add(new ImageSet { ImageSetId = set.Id });
		}

		var after = set.ImageIds.SkipWhile(id => id != image.ImageId).Skip(1).ToHashSet();
		int at = members.FindIndex(i => after.Contains(i.ImageId));
		members.Insert(at < 0 ? members.Count : at, image);
		SetMembers.Place(members, set.Id);

		await db.SaveChangesAsync(CancellationToken.None);
	}

	private List<TrashedFile> TrashAgain(Library library, IReadOnlyList<TrashedFile> files, List<TrashedFile> back)
	{
		var trashed = new List<TrashedFile>();
		foreach (var file in files)
		{
			if (!back.Contains(file))
			{
				trashed.Add(file);
			}
			else if (trash.Send(library, file.Path, out string? to) is null && to is not null)
			{
				trashed.Add(file with { Trashed = to });
			}
		}

		return trashed;
	}

	private bool TrashFiles(Library library, IEnumerable<LibraryFile> files, List<TrashProblem> problems, List<TrashedFile> trashed)
	{
		bool all = true;
		foreach (var file in files)
		{
			if (trash.Send(library, file.Path, out string? to) is { } problem)
			{
				problems.Add(problem);
				all = false;
			}
			else
			{
				file.Missing = true;
				if (to is not null)
				{
					trashed.Add(new TrashedFile(file.Path, file.Size, file.DateModified, to));
				}
			}
		}

		return all;
	}

	private byte[]? ReadThumbnail(Library library, string sha256)
	{
		try
		{
			return library.Thumbnails.Read(sha256);
		}
		catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
		{
			return null;
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			logger.LogWarning(e, "Couldn't keep the thumbnail of a deleted image to bring back in the library at {Root}", library.Root);
			return null;
		}
	}

	private void DeleteThumbnail(Library library, string sha256)
	{
		try
		{
			library.Thumbnails.Delete(sha256);
		}
		catch (DirectoryNotFoundException)
		{
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			logger.LogWarning(e, "Couldn't delete the thumbnail of a deleted image in the library at {Root}", library.Root);
		}
	}

	private void RestoreThumbnail(Library library, string sha256, byte[] thumbnail)
	{
		try
		{
			library.Thumbnails.Save(sha256, thumbnail);
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			logger.LogWarning(e, "Couldn't put back the thumbnail of an image brought back from the trash in the library at {Root}", library.Root);
		}
	}

	private sealed record Restored(string? Refusal, IReadOnlyList<TrashProblem> Left);
}
