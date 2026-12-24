using System.Security.Claims;
using Kura.Http;
using Kura.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Options;

namespace Kura.Devices;

public sealed class SessionService(Passwords passwords, SignInAttempts attempts, IOptions<KuraOptions> options, IServer server)
{
	public const string StampClaim = "stamp";

	public SessionResponse Get(HttpContext context) => new(
		Device.IsThisPc(context) ? DeviceKind.This : DeviceKind.Other,
		context.User.Identity?.IsAuthenticated == true,
		passwords.IsSet,
		options.Value.Network,
		Address());

	public async Task SignInAsync(HttpContext context, string? password)
	{
		var address = context.Connection.RemoteIpAddress;
		attempts.Check(address);
		if (passwords.Stamp is not { } stamp)
		{
			throw RefusedException.Conflict("kura has no password yet. Set one on the PC it runs on.");
		}

		if (!passwords.Verify(password ?? ""))
		{
			attempts.Failed(address);
			throw new RefusedException(StatusCodes.Status401Unauthorized, "That isn't kura's password.");
		}

		attempts.Succeeded(address);
		var identity = new ClaimsIdentity([new Claim(StampClaim, stamp)], CookieAuthenticationDefaults.AuthenticationScheme);
		await context.SignInAsync(
			CookieAuthenticationDefaults.AuthenticationScheme,
			new ClaimsPrincipal(identity),
			new AuthenticationProperties { IsPersistent = true });
	}

	public Task SignOutAsync(HttpContext context) => context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

	public void SetPassword(string? password) => passwords.Set(password);

	public void RemovePassword() => passwords.Remove();

	public void SignOutEverywhere() => passwords.SignOutEverywhere();

	private string? Address()
	{
		if (!options.Value.Network)
		{
			return null;
		}

		string? listening = server.Features.Get<IServerAddressesFeature>()?.Addresses.FirstOrDefault();
		return listening is not null && Uri.TryCreate(listening, UriKind.Absolute, out var uri)
			? $"http://{NetworkHosts.MachineName}:{uri.Port}"
			: null;
	}
}
