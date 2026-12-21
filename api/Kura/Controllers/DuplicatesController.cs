using Kura.Libraries;
using Kura.Models;
using Microsoft.AspNetCore.Mvc;

namespace Kura.Controllers;

[ApiController]
[Route("api/libraries/{libraryId}/duplicates")]
public sealed class DuplicatesController(DuplicateService duplicates) : ControllerBase
{
	[HttpGet]
	public Task<DuplicatesResponse> List(string libraryId, bool safe, CancellationToken cancellation) =>
		duplicates.ListAsync(libraryId, safe, cancellation);

	[HttpPost("keep")]
	public Task<KeptFilesResponse> Keep(string libraryId, KeepFilesRequest request, CancellationToken cancellation) =>
		duplicates.KeepAsync(libraryId, request, cancellation);

	[HttpPost("keep-all")]
	public async Task<IActionResult> KeepAll(string libraryId, KeepAllFilesRequest request, CancellationToken cancellation)
	{
		await duplicates.KeepAllAsync(libraryId, request, cancellation);
		return NoContent();
	}
}
