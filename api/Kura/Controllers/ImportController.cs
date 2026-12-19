using Kura.Folders;
using Kura.Models;
using Microsoft.AspNetCore.Mvc;

namespace Kura.Controllers;

[ApiController]
[Route("api/libraries/{libraryId}/import")]
public sealed class ImportController(ImportService imports) : ControllerBase
{
	[HttpPost("review")]
	public Task<ImportReviewResponse> Review(string libraryId, ImportRequest request, CancellationToken cancellation) =>
		imports.ReviewAsync(libraryId, request, cancellation);

	[HttpPost]
	public async Task<IActionResult> Import(string libraryId, ImportRequest request, CancellationToken cancellation)
	{
		await imports.ImportAsync(libraryId, request, cancellation);
		return Accepted();
	}
}
