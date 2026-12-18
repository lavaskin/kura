using Kura.Libraries;
using Microsoft.AspNetCore.Mvc;

namespace Kura.Controllers;

[ApiController]
[Route("api/events")]
public sealed class EventsController(LibraryService libraries, IHostApplicationLifetime lifetime) : ControllerBase
{
	public const string LibrariesEvent = "libraries";

	[HttpGet]
	public IResult Stream()
	{
		var until = CancellationTokenSource.CreateLinkedTokenSource(HttpContext.RequestAborted, lifetime.ApplicationStopping);
		HttpContext.Response.RegisterForDispose(until);
		return TypedResults.ServerSentEvents(libraries.WatchAsync(until.Token), LibrariesEvent);
	}
}
