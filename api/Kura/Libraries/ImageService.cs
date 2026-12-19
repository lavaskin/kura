using System.Text.RegularExpressions;
using Kura.Data;
using Kura.Desktop;
using Kura.Http;
using Kura.Indexing;
using Kura.Models;
using Kura.Tags;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;

namespace Kura.Libraries;

public sealed record Original(string Path, string ContentType);

public sealed partial class ImageService(
	LibraryService libraries,
	Trash trash,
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

		var shown = query.Shown(db.Images);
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

	public async Task<ImageDetailsResponse> DetailsAsync(string libraryId, int imageId, ImageListRequest list, CancellationToken cancellation)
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
		var tags = await new LibraryTags(db, time).OfImageAsync(imageId, cancellation);

		var position = query.PositionOf(image);
		var shown = query.Shown(db.Images);
		var next = await query.InOrder(query.Past(shown, position))
			.Select(ImageQuery.Response)
			.FirstOrDefaultAsync(cancellation);
		var previous = await query.InOrder(query.Past(shown, position, backwards: true), backwards: true)
			.Select(ImageQuery.Response)
			.FirstOrDefaultAsync(cancellation);
		return new ImageDetailsResponse(image, files, tags, previous, next);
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
		var ids = Chosen(request.Ids, "change");
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		if (request.Rating is not null && !await db.Settings.Select(s => s.Ratings).SingleAsync(cancellation))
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
		var ids = Chosen(request.Ids, "delete");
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

		var now = time.GetUtcNow().UtcDateTime;
		var deleted = new List<string>();
		var problems = new List<(string Path, Exception Problem)>();
		int kept = 0;
		foreach (var image in images)
		{
			var imageProblems = TrashFiles(library, image.Files.Where(f => !f.Missing));
			if (imageProblems.Count > 0)
			{
				problems.AddRange(imageProblems);
				kept++;
				continue;
			}

			db.Files.RemoveRange(image.Files);
			db.Images.Remove(image);
			if (remembered.TryGetValue(image.Sha256, out var before))
			{
				before.DateDeleted = now;
			}
			else
			{
				db.DeletedImages.Add(new DeletedImage { Sha256 = image.Sha256, DateDeleted = now });
			}

			deleted.Add(image.Sha256);
		}

		await db.SaveChangesAsync(CancellationToken.None);
		await library.RefreshAsync(db, CancellationToken.None);
		foreach (string sha256 in deleted)
		{
			ForgetThumbnail(library, sha256);
		}

		if (kept > 0)
		{
			throw RefusedException.Conflict(CouldntDelete(kept, images.Count, problems));
		}
	}

	public async Task ShowInFolderAsync(string libraryId, int fileId, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		string? path = await db.Files
			.Where(f => f.FileId == fileId && f.ImageId != null && !f.Missing)
			.Select(f => f.Path)
			.SingleOrDefaultAsync(cancellation);
		string full = library.FileOnDisk(path) ?? throw RefusedException.NotFound("Couldn't find that file.");
		await fileManager.ShowAsync(full);
	}

	public async Task<IReadOnlyList<UnreadableFileResponse>> UnreadableAsync(string libraryId, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		var files = await db.Files
			.Where(f => f.Problem != null)
			.OrderBy(f => f.Path)
			.Select(f => new { f.Path, Problem = f.Problem!.Value })
			.ToListAsync(cancellation);
		return [.. files.Select(f => new UnreadableFileResponse(f.Path, f.Problem.Reason()))];
	}

	private List<(string Path, Exception Problem)> TrashFiles(Library library, IEnumerable<LibraryFile> files)
	{
		var problems = new List<(string, Exception)>();
		foreach (var file in files)
		{
			try
			{
				string trashed = trash.Send(library.PathOf(file.Path));
				logger.LogInformation("Moved {Path} in the library at {Root} to {Trashed}", file.Path, library.Root, trashed);
				file.Missing = true;
			}
			catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
			{
				file.Missing = true;
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException)
			{
				logger.LogWarning(e, "Couldn't move {Path} in the library at {Root} to the trash", file.Path, library.Root);
				problems.Add((file.Path, e));
			}
		}

		return problems;
	}

	private void ForgetThumbnail(Library library, string sha256)
	{
		try
		{
			library.Thumbnails.Delete(sha256);
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			logger.LogWarning(e, "Couldn't delete the thumbnail of a deleted image in the library at {Root}", library.Root);
		}
	}

	private static string CouldntDelete(int kept, int chosen, List<(string Path, Exception Problem)> problems)
	{
		var (path, problem) = problems[0];
		string images = chosen == 1 ? "the image" : $"{kept} of the images";
		string files = problems.Count == 1 ? path : $"{path} and {problems.Count - 1} other files";
		string why = problem switch
		{
			UnauthorizedAccessException => $"kura isn't allowed to move {files} to the trash.",
			NoTrashException noTrash => $"{noTrash.Message}, so it can't move {files} there.",
			_ => $"kura couldn't move {files} to the trash.",
		};
		return $"Couldn't delete {images}: {why}";
	}

	private static List<int> Chosen(IReadOnlyList<int>? ids, string action) =>
		ids is { Count: > 0 } ? [.. ids.Distinct()] : throw RefusedException.BadRequest($"Couldn't {action} the images: choose some first.");

	[GeneratedRegex("^[0-9a-f]{64}$")]
	private static partial Regex Sha256();
}
