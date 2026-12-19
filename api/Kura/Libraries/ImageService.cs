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

public sealed partial class ImageService(
	LibraryService libraries,
	LibraryTrash trash,
	FileManager fileManager,
	TimeProvider time,
	ILogger<ImageService> logger)
{
	private const int PageSize = 100;
	private const int LargestPage = 500;

	private static readonly FileExtensionContentTypeProvider ContentTypes = new();

	public async Task<ImagePageResponse> PageAsync(string libraryId, ImageListRequest list, ImagePageRequest paging, CancellationToken cancellation)
	{
		var query = new ImageQuery(list);
		var from = paging.Cursor is null ? null : query.Read(paging.Cursor) ?? throw RefusedException.Unreadable("cursor");
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		int take = Math.Clamp(paging.Limit ?? PageSize, 1, LargestPage);
		await using var db = library.OpenDb();

		var shown = await query.ShownAsync(db, new LibraryTags(db, time), cancellation);
		if (paging.After is { } after)
		{
			shown = shown.Where(i => i.ImageId > after);
		}

		if (from is not null)
		{
			shown = query.Past(shown, from);
		}

		var images = await query.InOrder(shown).Take(take + 1).Select(ImageQuery.Response).ToListAsync(cancellation);
		var page = images.Take(take).ToList();
		return new ImagePageResponse(page, images.Count > take ? query.PositionOf(page[^1]).Token : null);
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
		var files = await db.Files
			.Where(f => f.ImageId == imageId)
			.OrderBy(f => f.Missing)
			.ThenBy(f => f.FileId)
			.Select(f => new ImageFileResponse(f.FileId, f.Path, f.Missing))
			.ToListAsync(cancellation);
		var libraryTags = new LibraryTags(db, time);
		var tags = await libraryTags.OfImageAsync(imageId, cancellation);

		var position = query.PositionOf(image);
		var shown = await query.ShownAsync(db, libraryTags, cancellation);
		var after = query.Past(shown, position);
		var next = await query.InOrder(after)
			.Select(ImageQuery.Response)
			.FirstOrDefaultAsync(cancellation);
		var previous = await query.InOrder(query.Past(shown, position, backwards: true), backwards: true)
			.Select(ImageQuery.Response)
			.FirstOrDefaultAsync(cancellation);
		int? remaining = details.Remaining ? await after.CountAsync(cancellation) : null;
		return new ImageDetailsResponse(image, files, tags, previous, next, remaining);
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

	public async Task ChangeAsync(string libraryId, ChangeImagesRequest request, CancellationToken cancellation)
	{
		var ids = ChosenIds.From(request.Ids, "Couldn't change the images");
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		if (request.Rating is not null && !await db.RatingsOnAsync(cancellation))
		{
			throw RefusedException.Conflict("Couldn't rate the images: ratings are off in this library. Turn them on in its settings.");
		}

		if (request.Archived is { } archived)
		{
			await db.Images
				.Where(i => ids.Contains(i.ImageId))
				.ExecuteUpdateAsync(set => set.SetProperty(i => i.Archived, archived), cancellation);
		}

		if (request.Rating is { } rating)
		{
			await db.Images
				.Where(i => ids.Contains(i.ImageId))
				.ExecuteUpdateAsync(set => set.SetProperty(i => i.Rating, rating), cancellation);
		}
	}

	public async Task DeleteAsync(string libraryId, DeleteImagesRequest request, CancellationToken cancellation)
	{
		var ids = ChosenIds.From(request.Ids, "Couldn't delete the images");
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		var images = await db.Images
			.Where(i => ids.Contains(i.ImageId))
			.Include(i => i.Files)
			.ToListAsync(cancellation);
		var hashes = images.Select(i => i.Sha256).ToList();
		var remembered = await db.DeletedImages
			.Where(d => hashes.Contains(d.Sha256))
			.ToDictionaryAsync(d => d.Sha256, cancellation);
		var given = (await db.ImageTags
			.Where(t => ids.Contains(t.ImageId) && t.Source != null)
			.Select(t => new { t.ImageId, t.TagId, Source = t.Source!.Value })
			.ToListAsync(cancellation))
			.ToLookup(t => t.ImageId, t => new GivenTag(t.TagId, t.Source));

		var now = time.GetUtcNow().UtcDateTime;
		var deleted = new List<TrashedImage>();
		var problems = new List<TrashProblem>();
		int kept = 0;
		foreach (var image in images)
		{
			var trashed = new List<TrashedFile>();
			if (!TrashFiles(library, image.Files.Where(f => !f.Missing), problems, trashed))
			{
				kept++;
				continue;
			}

			DateTime? deletedBeforeAt = null;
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

			deleted.Add(new TrashedImage(TrashedImage.Copy(image), trashed, [.. given[image.ImageId]], deletedBeforeAt, null));
		}

		await db.SaveChangesAsync(CancellationToken.None);
		await library.RefreshAsync(db, CancellationToken.None);
		foreach (var image in deleted)
		{
			library.RecentlyDeleted.Remember(image with { Thumbnail = ForgetThumbnail(library, image.Image.Sha256) });
		}

		if (kept > 0)
		{
			throw LibraryTrash.CouldntDelete("image", kept, images.Count, problems);
		}
	}

	public async Task RestoreAsync(string libraryId, RestoreImagesRequest request, CancellationToken cancellation)
	{
		var ids = ChosenIds.From(request.Ids, "Couldn't bring the images back");
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		var trashed = ids.Select(library.RecentlyDeleted.Find).ToList();
		if (trashed.Contains(null))
		{
			string which = ids.Count == 1 ? "the image" : "the images";
			throw RefusedException.NotFound(
				$"Couldn't bring {which} back: kura forgets where deleted images' files went when it restarts. Look for them in the trash.");
		}

		var refusals = new List<string>();
		foreach (var image in trashed)
		{
			if (await RestoreAsync(library, image!, cancellation) is { } refusal)
			{
				refusals.Add(refusal);
			}
		}

		await using var db = library.OpenDb();
		await library.RefreshAsync(db, CancellationToken.None);
		if (refusals.Count > 0)
		{
			string things = ids.Count == 1 ? "the image" : $"{refusals.Count} of the images";
			throw RefusedException.Conflict($"Couldn't bring {things} back: {refusals[0]}");
		}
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

	private async Task<string?> RestoreAsync(Library library, TrashedImage trashed, CancellationToken cancellation)
	{
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		if (await db.Images.AnyAsync(i => i.Sha256 == trashed.Image.Sha256 || i.ImageId == trashed.Image.ImageId, cancellation))
		{
			library.RecentlyDeleted.Forget(trashed.Image.ImageId);
			return "an image with the same contents is in the library again.";
		}

		var tagIds = trashed.Tags.Select(t => t.TagId).ToList();
		var stillTags = await db.Tags.Where(t => tagIds.Contains(t.TagId)).Select(t => t.TagId).ToListAsync(cancellation);
		var deletedBefore = await db.DeletedImages.SingleOrDefaultAsync(d => d.Sha256 == trashed.Image.Sha256, cancellation);
		var graph = await new LibraryTags(db, time).GraphAsync(cancellation);
		var paths = trashed.Files.Select(f => f.Path).ToList();
		var stale = await db.Files.Where(f => paths.Contains(f.Path)).ToDictionaryAsync(f => f.Path, StringComparer.Ordinal, cancellation);

		var image = db.Images.Add(TrashedImage.Copy(trashed.Image)).Entity;
		var back = new List<TrashedFile>();
		TrashProblem? problem = null;
		foreach (var file in trashed.Files)
		{
			if (trash.Restore(library, file.Path, file.Trashed) is { } couldnt)
			{
				problem ??= couldnt;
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
			return problem is null ? "its files weren't moved to the trash." : LibraryTrash.WhyNotBack(problem);
		}

		try
		{
			db.ImageTags.AddRange(trashed.Tags
				.Where(t => stillTags.Contains(t.TagId))
				.Select(t => new ImageTag { Image = image, TagId = t.TagId, Source = t.Source }));
			if (deletedBefore is not null && trashed.DeletedBeforeAt is { } before)
			{
				deletedBefore.DateDeleted = before;
			}
			else if (deletedBefore is not null)
			{
				db.DeletedImages.Remove(deletedBefore);
			}

			await db.SaveChangesAsync(CancellationToken.None);
			await new LibraryTags(db, time).RecomputeImpliedAsync(graph, [image.ImageId], CancellationToken.None);
			if (trashed.Thumbnail is { } thumbnail)
			{
				RestoreThumbnail(library, trashed.Image.Sha256, thumbnail);
			}

			await transaction.CommitAsync(CancellationToken.None);
		}
		catch
		{
			foreach (var file in back)
			{
				trash.Send(library, file.Path);
			}

			throw;
		}

		library.RecentlyDeleted.Forget(trashed.Image.ImageId);
		return null;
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

	private byte[]? ForgetThumbnail(Library library, string sha256)
	{
		byte[]? thumbnail = null;
		try
		{
			thumbnail = library.Thumbnails.Read(sha256);
			library.Thumbnails.Delete(sha256);
		}
		catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
		{
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			logger.LogWarning(e, "Couldn't delete the thumbnail of a deleted image in the library at {Root}", library.Root);
		}

		return thumbnail;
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

	[GeneratedRegex("^[0-9a-f]{64}$")]
	private static partial Regex Sha256();
}
