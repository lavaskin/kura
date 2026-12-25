using Kura.Models;
using Kura.Suggestions;
using Microsoft.AspNetCore.Mvc;

namespace Kura.Controllers;

[ApiController]
[Route("api/libraries/{libraryId}")]
public sealed class SuggestionsController(SuggestionService suggestions) : ControllerBase
{
	[HttpGet("images/{imageId:int}/suggestions")]
	public Task<ImageSuggestionsResponse> OfImage(string libraryId, int imageId, CancellationToken cancellation) =>
		suggestions.OfImageAsync(libraryId, imageId, cancellation);

	[HttpPost("suggestions/look-up")]
	public async Task<IActionResult> LookUp(string libraryId, CancellationToken cancellation)
	{
		await suggestions.LookUpAsync(libraryId, cancellation);
		return Accepted();
	}

	[HttpPost("images/{imageId:int}/suggestions/accept")]
	public Task<AcceptedSuggestionsResponse> Accept(string libraryId, int imageId, AcceptSuggestionsRequest request, CancellationToken cancellation) =>
		suggestions.AcceptAsync(libraryId, imageId, request, cancellation);

	[HttpPost("images/{imageId:int}/suggestions/undo")]
	public Task<UndoneSuggestionsResponse> Undo(string libraryId, int imageId, UndoSuggestionsRequest request, CancellationToken cancellation) =>
		suggestions.UndoAsync(libraryId, imageId, request, cancellation);

	[HttpPost("images/{imageId:int}/suggestions/dismiss")]
	public Task<ImageSuggestionsResponse> Dismiss(string libraryId, int imageId, DismissSuggestionsRequest request, CancellationToken cancellation) =>
		suggestions.DismissAsync(libraryId, imageId, request, cancellation);
}
