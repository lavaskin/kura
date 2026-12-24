using System.Reflection;
using Kura.Http;
using Kura.Models;
using Microsoft.AspNetCore.Mvc;

namespace Kura.Controllers;

[ApiController]
[Route("api/status")]
public sealed class StatusController : ControllerBase
{
	private static readonly string Version = typeof(Program).Assembly
		.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

	[HttpGet]
	[OpenToOtherDevices]
	public StatusResponse Get() => new(Version);
}
