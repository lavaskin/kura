using Kura.Libraries;
using Kura.Models;
using Kura.Tags;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Kura.Controllers;

[ApiController]
[Route("api/libraries/{libraryId}")]
public sealed class ImagesController(ImageService images, DeletionService deletion, ImageTagService imageTags) : ControllerBase
{
	private const string Immutable = "private, max-age=31536000, immutable";

	[HttpGet("images")]
	public Task<ImagePageResponse> Page(
		string libraryId,
		[FromQuery] ImageListRequest list,
		[FromQuery] ImagePageRequest paging,
		CancellationToken cancellation) =>
		images.PageAsync(libraryId, list, paging, cancellation);

	[HttpGet("images/{imageId:int}")]
	public Task<ImageDetailsResponse> Details(
		string libraryId,
		int imageId,
		[FromQuery] ImageListRequest list,
		[FromQuery] ImageDetailsRequest details,
		CancellationToken cancellation) =>
		images.DetailsAsync(libraryId, imageId, list, details, cancellation);

	[HttpPatch("images")]
	public async Task<IActionResult> Change(string libraryId, ChangeImagesRequest request, CancellationToken cancellation)
	{
		await images.ChangeAsync(libraryId, request, cancellation);
		return NoContent();
	}

	[HttpPost("images/delete")]
	public async Task<IActionResult> Delete(string libraryId, DeleteImagesRequest request, CancellationToken cancellation)
	{
		await deletion.DeleteAsync(libraryId, request, cancellation);
		return NoContent();
	}

	[HttpPost("images/restore")]
	public async Task<IActionResult> Restore(string libraryId, RestoreImagesRequest request, CancellationToken cancellation)
	{
		await deletion.RestoreAsync(libraryId, request, cancellation);
		return NoContent();
	}

	[HttpPost("images/{imageId:int}/tags")]
	public Task<ImageTagsResponse> AddTag(string libraryId, int imageId, AddImageTagRequest request, CancellationToken cancellation) =>
		imageTags.AddAsync(libraryId, imageId, request, cancellation);

	[HttpDelete("images/{imageId:int}/tags/{tagId:int}")]
	public Task<ImageTagsResponse> RemoveTag(string libraryId, int imageId, int tagId, CancellationToken cancellation) =>
		imageTags.RemoveAsync(libraryId, imageId, tagId, cancellation);

	[HttpGet("originals/{sha256}")]
	public async Task<IActionResult> Original(string libraryId, string sha256, CancellationToken cancellation)
	{
		var original = await images.OriginalAsync(libraryId, sha256, cancellation);
		Response.Headers[HeaderNames.CacheControl] = Immutable;
		return PhysicalFile(original.Path, original.ContentType, enableRangeProcessing: true);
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
