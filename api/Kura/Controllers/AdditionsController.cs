using Kura.Adding;
using Kura.Http;
using Kura.Models;
using Microsoft.AspNetCore.Mvc;

namespace Kura.Controllers;

[ApiController]
[Route("api/libraries/{libraryId}/additions")]
public sealed class AdditionsController(AdditionService additions) : ControllerBase
{
	[HttpPost]
	public async Task<IActionResult> Start(string libraryId, StartAdditionRequest request, CancellationToken cancellation) =>
		StatusCode(StatusCodes.Status201Created, await additions.StartAsync(libraryId, request, cancellation));

	[HttpGet("{additionId:int}")]
	public Task<AdditionResponse> Get(string libraryId, int additionId, CancellationToken cancellation) =>
		additions.GetAsync(libraryId, additionId, cancellation);

	[HttpPost("{additionId:int}/files")]
	[DisableRequestSizeLimit]
	[StreamedBody]
	public Task<AddedFileResponse> AddFile(string libraryId, int additionId, [FromQuery] AddFileRequest file, CancellationToken cancellation) =>
		additions.AddFileAsync(libraryId, additionId, file, Request.ContentType, Request.Body, cancellation);
}
