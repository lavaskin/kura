using Kura.Libraries;
using Kura.Models;
using Microsoft.AspNetCore.Mvc;

namespace Kura.Controllers;

[ApiController]
[Route("api/libraries/{libraryId}/unreadable")]
public sealed class UnreadableFilesController(UnreadableFileService files) : ControllerBase
{
	[HttpGet]
	public Task<IReadOnlyList<UnreadableFileResponse>> List(string libraryId, CancellationToken cancellation) =>
		files.ListAsync(libraryId, cancellation);

	[HttpPatch]
	public async Task<IActionResult> Change(string libraryId, ChangeUnreadableFilesRequest request, CancellationToken cancellation)
	{
		await files.ChangeAsync(libraryId, request, cancellation);
		return NoContent();
	}

	[HttpPost("delete")]
	public async Task<IActionResult> Delete(string libraryId, DeleteUnreadableFilesRequest request, CancellationToken cancellation)
	{
		await files.DeleteAsync(libraryId, request, cancellation);
		return NoContent();
	}

	[HttpPost("retry")]
	public async Task<IActionResult> Retry(string libraryId, RetryUnreadableFilesRequest request, CancellationToken cancellation)
	{
		await files.RetryAsync(libraryId, request, cancellation);
		return Accepted();
	}
}
