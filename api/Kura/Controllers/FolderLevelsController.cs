using Kura.Models;
using Kura.Tags;
using Microsoft.AspNetCore.Mvc;

namespace Kura.Controllers;

[ApiController]
[Route("api/libraries/{libraryId}/folder-levels")]
public sealed class FolderLevelsController(CategoryService categories) : ControllerBase
{
	[HttpPut]
	public Task<IReadOnlyList<CategoryResponse>> Save(string libraryId, FolderLevelsRequest request, CancellationToken cancellation) =>
		categories.SaveFolderLevelsAsync(libraryId, request, cancellation);
}
