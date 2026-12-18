using Kura.Libraries;
using Kura.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Kura.Controllers;

[ApiController]
[Route("api/libraries/{libraryId}")]
public sealed class ImagesController(ImageService images) : ControllerBase
{
	[HttpGet("images")]
	public Task<ImagePageResponse> Page(string libraryId, int? before, int? after, int? limit, CancellationToken cancellation) =>
		images.PageAsync(libraryId, before, after, limit, cancellation);

	[HttpGet("thumbnails/{sha256}")]
	public IActionResult Thumbnail(string libraryId, string sha256)
	{
		string path = images.ThumbnailPath(libraryId, sha256);
		Response.Headers[HeaderNames.CacheControl] = "private, max-age=31536000, immutable";
		return PhysicalFile(path, "image/webp");
	}
}
