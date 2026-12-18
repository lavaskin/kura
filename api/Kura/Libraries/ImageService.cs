using System.Text.RegularExpressions;
using Kura.Http;
using Kura.Indexing;
using Kura.Models;
using Microsoft.EntityFrameworkCore;

namespace Kura.Libraries;

public sealed partial class ImageService(LibraryService libraries)
{
	public const int PageSize = 100;
	private const int LargestPage = 500;

	public async Task<ImagePageResponse> PageAsync(string libraryId, int? before, int? after, int? limit, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		int take = Math.Clamp(limit ?? PageSize, 1, LargestPage);
		await using var db = library.OpenDb();

		var images = db.Images.Where(i => i.Files.Any(f => !f.Missing));
		if (before is { } beforeId)
		{
			images = images.Where(i => i.ImageId < beforeId);
		}

		if (after is { } afterId)
		{
			images = images.Where(i => i.ImageId > afterId);
		}

		var rows = await images
			.OrderByDescending(i => i.ImageId)
			.Take(take + 1)
			.Select(i => new
			{
				i.ImageId,
				i.Sha256,
				i.Md5,
				i.Width,
				i.Height,
				i.MediaType,
				i.DurationSeconds,
				i.Archived,
				Path = i.Files.Where(f => !f.Missing).OrderBy(f => f.FileId).Select(f => f.Path).First(),
			})
			.ToListAsync(cancellation);

		return new ImagePageResponse(
			[.. rows.Take(take).Select(r => new ImageResponse(r.ImageId, r.Sha256, r.Md5, r.Width, r.Height, r.MediaType, r.DurationSeconds, r.Archived, Path.GetFileName(r.Path)))],
			rows.Count > take);
	}

	public string ThumbnailPath(string libraryId, string sha256)
	{
		var library = libraries.Find(libraryId);
		string? path = Sha256().IsMatch(sha256) ? library.Thumbnails.PathOf(sha256) : null;
		return path is not null && File.Exists(path) ? path : throw RefusedException.NotFound("Couldn't find that thumbnail.");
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

	[GeneratedRegex("^[0-9a-f]{64}$")]
	private static partial Regex Sha256();
}
