using Kura.Libraries;
using Kura.Models;
using Microsoft.AspNetCore.Mvc;

namespace Kura.Controllers;

[ApiController]
[Route("api/libraries")]
public sealed class LibrariesController(LibraryService libraries, ImageService images) : ControllerBase
{
	[HttpGet]
	public IReadOnlyList<LibraryResponse> List() => libraries.List();

	[HttpGet("{id}")]
	public LibraryResponse Get(string id) => libraries.Get(id);

	[HttpPost]
	public async Task<ActionResult<LibraryResponse>> Add(AddLibraryRequest request, CancellationToken cancellation)
	{
		var library = await libraries.AddAsync(request.Path, cancellation);
		return Created($"/api/libraries/{Uri.EscapeDataString(library.Id)}", library);
	}

	[HttpDelete("{id}")]
	public async Task<IActionResult> Remove(string id, CancellationToken cancellation)
	{
		await libraries.RemoveAsync(id, cancellation);
		return NoContent();
	}

	[HttpGet("{id}/unreadable")]
	public Task<IReadOnlyList<UnreadableFileResponse>> Unreadable(string id, CancellationToken cancellation) =>
		images.UnreadableAsync(id, cancellation);

	[HttpGet("{id}/snapshots")]
	public Task<SnapshotListResponse> Snapshots(string id, CancellationToken cancellation) =>
		libraries.SnapshotsAsync(id, cancellation);
}
