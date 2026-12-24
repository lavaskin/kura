using Kura.Libraries;
using Kura.Models;
using Microsoft.AspNetCore.Mvc;

namespace Kura.Controllers;

[ApiController]
[Route("api/libraries/{libraryId}/similar")]
public sealed class SimilarController(SimilarService similar) : ControllerBase
{
	[HttpGet]
	public Task<IReadOnlyList<SimilarResponse>> List(string libraryId, CancellationToken cancellation) =>
		similar.ListAsync(libraryId, cancellation);

	[HttpPost("keep")]
	public Task<KeptSimilarResponse> Keep(string libraryId, KeepSimilarRequest request, CancellationToken cancellation) =>
		similar.KeepAsync(libraryId, request, cancellation);

	[HttpPost("not-duplicates")]
	public async Task<IActionResult> NotDuplicates(string libraryId, NotDuplicatesRequest request, CancellationToken cancellation)
	{
		await similar.NotDuplicatesAsync(libraryId, request, cancellation);
		return NoContent();
	}
}
