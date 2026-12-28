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

	[HttpGet("images/count")]
	public Task<ImageCountResponse> Count(
		string libraryId,
		[FromQuery] ImageListRequest list,
		[FromQuery] int? through,
		CancellationToken cancellation) =>
		images.CountAsync(libraryId, list, through, cancellation);

	[HttpPost("images/selection")]
	public Task<SelectionResponse> Selection(string libraryId, ImageChoiceRequest request, CancellationToken cancellation) =>
		images.SelectionAsync(libraryId, request, cancellation);

	[HttpPatch("images")]
	public Task<ChangedImagesResponse> Change(string libraryId, ChangeImagesRequest request, CancellationToken cancellation) =>
		images.ChangeAsync(libraryId, request, cancellation);

	[HttpPut("images/{imageId:int}/source")]
	public Task<ImageSourceResponse> SetSource(string libraryId, int imageId, SetImageSourceRequest request, CancellationToken cancellation) =>
		images.SetSourceAsync(libraryId, imageId, request, cancellation);

	[HttpPost("images/delete")]
	public Task<DeletedImagesResponse> Delete(string libraryId, DeleteImagesRequest request, CancellationToken cancellation) =>
		deletion.DeleteAsync(libraryId, request, cancellation);

	[HttpPost("images/tags")]
	public Task<TaggedImagesResponse> AddTagToMany(string libraryId, TagImagesRequest request, CancellationToken cancellation) =>
		imageTags.AddToManyAsync(libraryId, request, cancellation);

	[HttpPost("images/tags/remove")]
	public Task<TaggedImagesResponse> RemoveTagFromMany(string libraryId, UntagImagesRequest request, CancellationToken cancellation) =>
		imageTags.RemoveFromManyAsync(libraryId, request, cancellation);

	[HttpPost("images/restore")]
	public Task<RestoreImagesResponse> Restore(string libraryId, RestoreImagesRequest request, CancellationToken cancellation) =>
		deletion.RestoreAsync(libraryId, request, cancellation);

	[HttpPost("images/{imageId:int}/tags")]
	public Task<ImageTagsResponse> AddTag(string libraryId, int imageId, AddImageTagRequest request, CancellationToken cancellation) =>
		imageTags.AddAsync(libraryId, imageId, request, cancellation);

	[HttpDelete("images/{imageId:int}/tags/{tagId:int}")]
	public Task<ImageTagsResponse> RemoveTag(
		string libraryId,
		int imageId,
		int tagId,
		CancellationToken cancellation,
		[FromQuery] bool deleteIfUnused = false) =>
		imageTags.RemoveAsync(libraryId, imageId, tagId, deleteIfUnused, cancellation);

	[HttpGet("originals/{sha256}/{fileName?}")]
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
