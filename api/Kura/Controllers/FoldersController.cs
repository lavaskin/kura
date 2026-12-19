using Kura.Desktop;
using Kura.Models;
using Microsoft.AspNetCore.Mvc;

namespace Kura.Controllers;

[ApiController]
[Route("api/folders")]
public sealed class FoldersController(FolderPicker picker) : ControllerBase
{
	[HttpPost("choose")]
	public async Task<ChosenFolderResponse> Choose(ChooseFolderRequest request, CancellationToken cancellation) =>
		new(await picker.ChooseAsync(request.From, cancellation));
}
