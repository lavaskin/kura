using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.Extensions.Options;

namespace Kura.Devices;

public static class DeviceSetup
{
	public const string CookieName = "kura";

	public static readonly TimeSpan SignedInFor = TimeSpan.FromDays(180);

	public static WebApplicationBuilder AddOtherDevices(this WebApplicationBuilder builder)
	{
		if (builder.Configuration.GetValue<bool>($"{KuraOptions.Section}:{nameof(KuraOptions.Network)}")
			&& builder.Configuration[WebHostDefaults.ServerUrlsKey] is { Length: > 0 } urls)
		{
			builder.WebHost.UseUrls([.. urls.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(OnEveryAddress)]);
		}

		var services = builder.Services;
		services.AddSingleton<Passwords>();
		services.AddSingleton<SignInAttempts>();
		services.AddSingleton<SessionService>();

		services.AddOptions<HostFilteringOptions>().PostConfigure<IOptions<KuraOptions>>((hosts, kura) =>
		{
			if (kura.Value.Network)
			{
				hosts.AllowedHosts = [.. hosts.AllowedHosts, .. NetworkHosts.All()];
			}
		});

		services.AddDataProtection().SetApplicationName("kura");
		services.AddOptions<KeyManagementOptions>().Configure<IOptions<KuraOptions>, ILoggerFactory>((keys, kura, logs) =>
			keys.XmlRepository = new FileSystemXmlRepository(new DirectoryInfo(Path.Combine(kura.Value.ConfigFolderOrDefault(), "keys")), logs));

		services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
		{
			options.Cookie.Name = CookieName;
			options.Cookie.HttpOnly = true;
			options.Cookie.SameSite = SameSiteMode.Strict;
			options.Cookie.SecurePolicy = CookieSecurePolicy.None;
			options.Cookie.IsEssential = true;
			options.ExpireTimeSpan = SignedInFor;
			options.SlidingExpiration = true;
			options.Events.OnValidatePrincipal = async context =>
			{
				string? stamp = context.Principal?.FindFirst(SessionService.StampClaim)?.Value;
				string? current = context.HttpContext.RequestServices.GetRequiredService<Passwords>().Stamp;
				if (current is null || stamp != current)
				{
					context.RejectPrincipal();
					await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
				}
			};
		});

		return builder;
	}

	private static string OnEveryAddress(string url)
	{
		var uri = new Uri(url);
		return $"{uri.Scheme}://0.0.0.0:{uri.Port}";
	}
}
