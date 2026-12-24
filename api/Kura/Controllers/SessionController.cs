using Kura.Devices;
using Kura.Http;
using Kura.Models;
using Microsoft.AspNetCore.Mvc;

namespace Kura.Controllers;

[ApiController]
[Route("api/session")]
public sealed class SessionController(SessionService sessions, Passwords passwords) : ControllerBase
{
	[HttpGet]
	[OpenToOtherDevices]
	public SessionResponse Get() => sessions.Get(HttpContext);

	[HttpPost]
	[OpenToOtherDevices]
	public async Task<IActionResult> SignIn(PasswordRequest request)
	{
		await sessions.SignInAsync(HttpContext, request.Password);
		return NoContent();
	}

	[HttpDelete]
	[OpenToOtherDevices]
	public async Task<IActionResult> SignOutHere()
	{
		await sessions.SignOutAsync(HttpContext);
		return NoContent();
	}

	[HttpPut("password")]
	public IActionResult SetPassword(PasswordRequest request)
	{
		passwords.Set(request.Password);
		return NoContent();
	}

	[HttpDelete("password")]
	public IActionResult RemovePassword()
	{
		passwords.Remove();
		return NoContent();
	}

	[HttpPost("sign-out-everywhere")]
	public IActionResult SignOutEverywhere()
	{
		passwords.SignOutEverywhere();
		return NoContent();
	}
}
