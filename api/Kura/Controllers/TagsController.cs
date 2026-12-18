using Kura.Models;
using Kura.Tags;
using Microsoft.AspNetCore.Mvc;

namespace Kura.Controllers;

[ApiController]
[Route("api/libraries/{libraryId}")]
public sealed class TagsController(TagService tags) : ControllerBase
{
	[HttpGet("tags")]
	public Task<TagListResponse> List(string libraryId, [FromQuery] TagListRequest request, CancellationToken cancellation) =>
		tags.ListAsync(libraryId, request, cancellation);

	[HttpPost("tags")]
	public async Task<ActionResult<TagResponse>> Create(string libraryId, CreateTagRequest request, CancellationToken cancellation)
	{
		var tag = await tags.CreateAsync(libraryId, request, cancellation);
		return Created($"/api/libraries/{Uri.EscapeDataString(libraryId)}/tags/{tag.Id}", tag);
	}

	[HttpGet("tags/autocomplete")]
	public Task<IReadOnlyList<TagCompletionResponse>> Autocomplete(string libraryId, string? q, CancellationToken cancellation) =>
		tags.AutocompleteAsync(libraryId, q, cancellation);

	[HttpGet("tags/find")]
	public Task<TagResponse> Find(string libraryId, string? name, CancellationToken cancellation) =>
		tags.FindAsync(libraryId, name, cancellation);

	[HttpGet("tags/{tagId:int}")]
	public Task<TagDetailsResponse> Details(string libraryId, int tagId, CancellationToken cancellation) =>
		tags.DetailsAsync(libraryId, tagId, cancellation);

	[HttpPatch("tags/{tagId:int}")]
	public Task<TagDetailsResponse> Change(string libraryId, int tagId, ChangeTagRequest request, CancellationToken cancellation) =>
		tags.ChangeAsync(libraryId, tagId, request, cancellation);

	[HttpDelete("tags/{tagId:int}")]
	public async Task<IActionResult> Delete(string libraryId, int tagId, CancellationToken cancellation)
	{
		await tags.DeleteAsync(libraryId, tagId, cancellation);
		return NoContent();
	}

	[HttpPost("tags/{tagId:int}/aliases")]
	public async Task<IActionResult> AddAlias(string libraryId, int tagId, AddAliasRequest request, CancellationToken cancellation)
	{
		await tags.AddAliasAsync(libraryId, tagId, request, cancellation);
		return NoContent();
	}

	[HttpDelete("tags/{tagId:int}/aliases")]
	public async Task<IActionResult> RemoveAlias(string libraryId, int tagId, string? name, CancellationToken cancellation)
	{
		await tags.RemoveAliasAsync(libraryId, tagId, name, cancellation);
		return NoContent();
	}

	[HttpPost("implications")]
	public async Task<IActionResult> AddImplication(string libraryId, AddImplicationRequest request, CancellationToken cancellation)
	{
		await tags.AddImplicationAsync(libraryId, request, cancellation);
		return NoContent();
	}

	[HttpDelete("implications/{tagId:int}/{impliedTagId:int}")]
	public async Task<IActionResult> RemoveImplication(string libraryId, int tagId, int impliedTagId, CancellationToken cancellation)
	{
		await tags.RemoveImplicationAsync(libraryId, tagId, impliedTagId, cancellation);
		return NoContent();
	}
}
