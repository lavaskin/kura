using System.Text.RegularExpressions;
using Kura.Data;
using Kura.Desktop;
using Kura.Http;
using Kura.Indexing;
using Kura.Models;
using Microsoft.EntityFrameworkCore;

namespace Kura.Libraries;

public sealed record Original(string Path, string Name);

public sealed partial class ImageService(
	LibraryService libraries,
	Trash trash,
	FileManager fileManager,
	TimeProvider time,
	ILogger<ImageService> logger)
{
	public const int PageSize = 100;
	private const int LargestPage = 500;

	public async Task<ImagePageResponse> PageAsync(
		string libraryId,
		ImageListRequest list,
		string? cursor,
		int? after,
		int? limit,
		CancellationToken cancellation)
	{
		var query = new ImageQuery(list);
		var from = cursor is null ? null : ImagePosition.Parse(cursor) ?? throw Unreadable("cursor");
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		int take = Math.Clamp(limit ?? PageSize, 1, LargestPage);
		await using var db = library.OpenDb();

		var images = query.Shown(db.Images);
		if (after is { } afterId)
		{
			images = images.Where(i => i.ImageId > afterId);
		}

		if (from is not null)
		{
			images = query.Past(images, from);
		}

		var rows = await query.InOrder(images).Take(take + 1).Select(ImageRow.FromImage).ToListAsync(cancellation);
		var page = rows.Take(take).ToList();
		return new ImagePageResponse(
			[.. page.Select(r => r.ToResponse())],
			rows.Count > take ? query.PositionOf(page[^1]).Token : null);
	}

	public async Task<ImageDetailsResponse> DetailsAsync(string libraryId, int imageId, ImageListRequest list, CancellationToken cancellation)
	{
		var query = new ImageQuery(list);
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();

		var image = await db.Images
			.Where(i => i.ImageId == imageId && i.Files.Any(f => !f.Missing))
			.Select(ImageRow.FromImage)
			.SingleOrDefaultAsync(cancellation) ?? throw RefusedException.NotFound("Couldn't find that image.");
		var files = await db.Files
			.Where(f => f.ImageId == imageId)
			.OrderBy(f => f.Missing)
			.ThenBy(f => f.Path)
			.Select(f => new ImageFileResponse(f.FileId, f.Path, f.Missing))
			.ToListAsync(cancellation);

		var position = query.PositionOf(image);
		var shown = query.Shown(db.Images);
		var next = await query.InOrder(query.Past(shown, position))
			.Select(ImageRow.FromImage)
			.FirstOrDefaultAsync(cancellation);
		var previous = await query.InOrder(query.Past(shown, position, backwards: true), backwards: true)
			.Select(ImageRow.FromImage)
			.FirstOrDefaultAsync(cancellation);
		return new ImageDetailsResponse(image.ToResponse(), files, previous?.ToResponse(), next?.ToResponse());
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
		string? full = path is null ? null : Path.Combine(library.Root, path);
		return full is not null && File.Exists(full)
			? new Original(full, Path.GetFileName(full))
			: throw RefusedException.NotFound("Couldn't find that image's file.");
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
		if (request.Archived is { } archived)
		{
			await db.Images
				.Where(i => ids.Contains(i.ImageId))
				.ExecuteUpdateAsync(set => set.SetProperty(i => i.Archived, archived), cancellation);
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
			throw new RefusedException(StatusCodes.Status409Conflict, CouldntDelete(kept, images.Count, problems));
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
		string? full = path is null ? null : Path.Combine(library.Root, path);
		if (full is null || !File.Exists(full))
		{
			throw RefusedException.NotFound("Couldn't find that file.");
		}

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
				string trashed = trash.Send(Path.Combine(library.Root, file.Path));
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
		ids is { Count: > 0 } ? [.. ids.Distinct()] : throw new RefusedException(StatusCodes.Status400BadRequest, $"Couldn't {action} the images: choose some first.");

	private static RefusedException Unreadable(string field) =>
		new(StatusCodes.Status400BadRequest, $"The request couldn't be read ({field}).");

	[GeneratedRegex("^[0-9a-f]{64}$")]
	private static partial Regex Sha256();
}
