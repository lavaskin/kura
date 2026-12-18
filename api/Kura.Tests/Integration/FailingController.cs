using Microsoft.AspNetCore.Mvc;

namespace Kura.Tests.Integration;

[ApiController]
[Route("api/failing")]
public sealed class FailingController : ControllerBase
{
	public const string Secret = "a detail only the log should see";

	[HttpGet]
	public IActionResult Throw() => throw new InvalidOperationException(Secret);

	[HttpPost]
	public IActionResult Read(FailingRequest request) => Ok(request);
}

public sealed record FailingRequest(int Count);
