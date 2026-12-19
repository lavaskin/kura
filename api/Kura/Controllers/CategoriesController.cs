using Kura.Models;
using Kura.Tags;
using Microsoft.AspNetCore.Mvc;

namespace Kura.Controllers;

[ApiController]
[Route("api/libraries/{libraryId}/categories")]
public sealed class CategoriesController(CategoryService categories) : ControllerBase
{
	[HttpGet]
	public Task<IReadOnlyList<CategoryResponse>> List(string libraryId, CancellationToken cancellation) =>
		categories.ListAsync(libraryId, cancellation);

	[HttpPost]
	public Task<IReadOnlyList<CategoryResponse>> Add(string libraryId, AddCategoryRequest request, CancellationToken cancellation) =>
		categories.AddAsync(libraryId, request, cancellation);

	[HttpPatch("{categoryId:int}")]
	public Task<IReadOnlyList<CategoryResponse>> Change(
		string libraryId,
		int categoryId,
		ChangeCategoryRequest request,
		CancellationToken cancellation) =>
		categories.ChangeAsync(libraryId, categoryId, request, cancellation);

	[HttpDelete("{categoryId:int}")]
	public Task<IReadOnlyList<CategoryResponse>> Delete(string libraryId, int categoryId, int? moveTagsTo, CancellationToken cancellation) =>
		categories.DeleteAsync(libraryId, categoryId, moveTagsTo, cancellation);

	[HttpPost("{categoryId:int}/prefixes")]
	public Task<IReadOnlyList<CategoryResponse>> AddPrefix(
		string libraryId,
		int categoryId,
		AddPrefixRequest request,
		CancellationToken cancellation) =>
		categories.AddPrefixAsync(libraryId, categoryId, request, cancellation);

	[HttpDelete("{categoryId:int}/prefixes")]
	public Task<IReadOnlyList<CategoryResponse>> RemovePrefix(string libraryId, int categoryId, string? name, CancellationToken cancellation) =>
		categories.RemovePrefixAsync(libraryId, categoryId, name, cancellation);
}
