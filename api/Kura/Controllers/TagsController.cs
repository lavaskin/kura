using Kura.Models;
using Kura.Tags;
using Microsoft.AspNetCore.Mvc;

namespace Kura.Controllers;

[ApiController]
[Route("api/libraries/{libraryId}/tags")]
public sealed class TagsController(TagService tags) : ControllerBase
{
	[HttpGet]
	public Task<TagListResponse> List(string libraryId, [FromQuery] TagListRequest request, CancellationToken cancellation) =>
		tags.ListAsync(libraryId, request, cancellation);

	[HttpPost]
	public async Task<ActionResult<TagResponse>> Create(string libraryId, CreateTagRequest request, CancellationToken cancellation)
	{
		var tag = await tags.CreateAsync(libraryId, request, cancellation);
		return Created($"/api/libraries/{Uri.EscapeDataString(libraryId)}/tags/{tag.Id}", tag);
	}

	[HttpGet("autocomplete")]
	public Task<IReadOnlyList<TagCompletionResponse>> Autocomplete(
		string libraryId,
		[FromQuery] TagCompletionRequest request,
		CancellationToken cancellation) =>
		tags.AutocompleteAsync(libraryId, request, cancellation);

	[HttpGet("find")]
	public Task<TagResponse> Find(string libraryId, string? name, CancellationToken cancellation) =>
		tags.FindAsync(libraryId, name, cancellation);

	[HttpGet("resolve")]
	public Task<TypedTagResponse> Resolve(string libraryId, string? name, CancellationToken cancellation) =>
		tags.ResolveAsync(libraryId, name, cancellation);

	[HttpGet("{tagId:int}")]
	public Task<TagDetailsResponse> Details(string libraryId, int tagId, CancellationToken cancellation) =>
		tags.DetailsAsync(libraryId, tagId, cancellation);

	[HttpPatch("{tagId:int}")]
	public Task<TagDetailsResponse> Change(string libraryId, int tagId, ChangeTagRequest request, CancellationToken cancellation) =>
		tags.ChangeAsync(libraryId, tagId, request, cancellation);

	[HttpDelete("{tagId:int}")]
	public async Task<IActionResult> Delete(string libraryId, int tagId, bool unused, CancellationToken cancellation)
	{
		await tags.DeleteAsync(libraryId, tagId, unused, cancellation);
		return NoContent();
	}

	[HttpPost("{tagId:int}/aliases")]
	public async Task<IActionResult> AddAlias(string libraryId, int tagId, AddAliasRequest request, CancellationToken cancellation)
	{
		await tags.AddAliasAsync(libraryId, tagId, request, cancellation);
		return NoContent();
	}

	[HttpDelete("{tagId:int}/aliases")]
	public async Task<IActionResult> RemoveAlias(string libraryId, int tagId, string? name, CancellationToken cancellation)
	{
		await tags.RemoveAliasAsync(libraryId, tagId, name, cancellation);
		return NoContent();
	}

	[HttpPost("{tagId:int}/parents")]
	public async Task<IActionResult> AddParent(string libraryId, int tagId, AddImplicationRequest request, CancellationToken cancellation)
	{
		await tags.AddParentAsync(libraryId, tagId, request, cancellation);
		return NoContent();
	}

	[HttpDelete("{tagId:int}/parents/{parentId:int}")]
	public async Task<IActionResult> RemoveParent(string libraryId, int tagId, int parentId, CancellationToken cancellation)
	{
		await tags.RemoveParentAsync(libraryId, tagId, parentId, cancellation);
		return NoContent();
	}

	[HttpPost("{tagId:int}/children")]
	public async Task<IActionResult> AddChild(string libraryId, int tagId, AddImplicationRequest request, CancellationToken cancellation)
	{
		await tags.AddChildAsync(libraryId, tagId, request, cancellation);
		return NoContent();
	}

	[HttpDelete("{tagId:int}/children/{childId:int}")]
	public async Task<IActionResult> RemoveChild(string libraryId, int tagId, int childId, CancellationToken cancellation)
	{
		await tags.RemoveChildAsync(libraryId, tagId, childId, cancellation);
		return NoContent();
	}
}
