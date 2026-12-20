using Kura.Models;
using Kura.Tags;
using Microsoft.AspNetCore.Mvc;

namespace Kura.Controllers;

[ApiController]
[Route("api/libraries/{libraryId}/presets")]
public sealed class PresetsController(PresetService presets) : ControllerBase
{
	[HttpGet]
	public Task<IReadOnlyList<PresetResponse>> List(string libraryId, CancellationToken cancellation) =>
		presets.ListAsync(libraryId, cancellation);

	[HttpPut("{key:int}")]
	public Task<IReadOnlyList<PresetResponse>> Set(string libraryId, int key, SetPresetRequest request, CancellationToken cancellation) =>
		presets.SetAsync(libraryId, key, request, cancellation);

	[HttpDelete("{key:int}")]
	public Task<IReadOnlyList<PresetResponse>> Remove(string libraryId, int key, CancellationToken cancellation) =>
		presets.RemoveAsync(libraryId, key, cancellation);
}
