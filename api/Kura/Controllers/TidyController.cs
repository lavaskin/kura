using Kura.Folders;
using Kura.Models;
using Microsoft.AspNetCore.Mvc;

namespace Kura.Controllers;

[ApiController]
[Route("api/libraries/{libraryId}/tidy")]
public sealed class TidyController(TidyService tidy) : ControllerBase
{
	[HttpGet]
	public Task<TidyResponse> Get(string libraryId, CancellationToken cancellation) => tidy.GetAsync(libraryId, cancellation);

	[HttpPost]
	public async Task<IActionResult> Tidy(string libraryId, CancellationToken cancellation)
	{
		await tidy.TidyAsync(libraryId, cancellation);
		return Accepted();
	}

	[HttpPost("undo")]
	public async Task<IActionResult> Undo(string libraryId, CancellationToken cancellation)
	{
		await tidy.UndoAsync(libraryId, cancellation);
		return Accepted();
	}
}
