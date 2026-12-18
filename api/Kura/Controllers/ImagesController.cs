using Kura.Libraries;
using Kura.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Net.Http.Headers;

namespace Kura.Controllers;

[ApiController]
[Route("api/libraries/{libraryId}")]
public sealed class ImagesController(ImageService images) : ControllerBase
{
	private const string Immutable = "private, max-age=31536000, immutable";

	private static readonly FileExtensionContentTypeProvider ContentTypes = new();

	[HttpGet("images")]
	public Task<ImagePageResponse> Page(
		string libraryId,
		[FromQuery] ImageListRequest list,
		string? cursor,
		int? after,
		int? limit,
		CancellationToken cancellation) =>
		images.PageAsync(libraryId, list, cursor, after, limit, cancellation);

	[HttpGet("images/{imageId:int}")]
	public Task<ImageDetailsResponse> Details(string libraryId, int imageId, [FromQuery] ImageListRequest list, CancellationToken cancellation) =>
		images.DetailsAsync(libraryId, imageId, list, cancellation);

	[HttpPatch("images")]
	public async Task<IActionResult> Change(string libraryId, ChangeImagesRequest request, CancellationToken cancellation)
	{
		await images.ChangeAsync(libraryId, request, cancellation);
		return NoContent();
	}

	[HttpPost("images/delete")]
	public async Task<IActionResult> Delete(string libraryId, DeleteImagesRequest request, CancellationToken cancellation)
	{
		await images.DeleteAsync(libraryId, request, cancellation);
		return NoContent();
	}

	[HttpGet("originals/{sha256}")]
	public async Task<IActionResult> Original(string libraryId, string sha256, CancellationToken cancellation)
	{
		var original = await images.OriginalAsync(libraryId, sha256, cancellation);
		Response.Headers[HeaderNames.CacheControl] = Immutable;
		string contentType = ContentTypes.TryGetContentType(original.Name, out string? known) ? known : "application/octet-stream";
		return PhysicalFile(original.Path, contentType, enableRangeProcessing: true);
	}

	[HttpGet("thumbnails/{sha256}")]
	public IActionResult Thumbnail(string libraryId, string sha256)
	{
		string path = images.ThumbnailPath(libraryId, sha256);
		Response.Headers[HeaderNames.CacheControl] = Immutable;
		return PhysicalFile(path, "image/webp");
	}

	[HttpPost("files/{fileId:int}/show-in-folder")]
	public async Task<IActionResult> ShowInFolder(string libraryId, int fileId, CancellationToken cancellation)
	{
		await images.ShowInFolderAsync(libraryId, fileId, cancellation);
		return NoContent();
	}
}
