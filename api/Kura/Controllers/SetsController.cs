using Kura.Libraries;
using Kura.Models;
using Microsoft.AspNetCore.Mvc;

namespace Kura.Controllers;

[ApiController]
[Route("api/libraries/{libraryId}/sets")]
public sealed class SetsController(SetService sets) : ControllerBase
{
	[HttpPost]
	public Task<ImageSetResponse> Make(string libraryId, MakeSetRequest request, CancellationToken cancellation) =>
		sets.MakeAsync(libraryId, request, cancellation);

	[HttpPatch("{setId:int}")]
	public Task<ImageSetResponse> Move(
		string libraryId,
		int setId,
		MoveSetImageRequest request,
		CancellationToken cancellation = default) =>
		sets.MoveAsync(libraryId, setId, request, cancellation);

	[HttpPost("remove")]
	public Task<RemovedFromSetResponse> Remove(string libraryId, RemoveFromSetRequest request, CancellationToken cancellation) =>
		sets.RemoveAsync(libraryId, request, cancellation);
}
