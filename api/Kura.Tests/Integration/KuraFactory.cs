using Kura.Desktop;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Kura.Tests.Integration;

public sealed class KuraFactory : WebApplicationFactory<Program>
{
	public const string IndexMarker = "kura-test-index";

	private readonly TempFolder _webRoot = new();
	private readonly TempFolder _config = new();
	private readonly TempFolder _trash = new();

	public KuraFactory()
	{
		File.WriteAllText(Path.Combine(_webRoot.Path, "index.html"), $"<!doctype html><title>{IndexMarker}</title>");
		File.WriteAllText(Path.Combine(_webRoot.Path, "favicon.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\"/>");
		File.WriteAllText(Path.Combine(_webRoot.Path, "manifest.webmanifest"), "{}");
		File.WriteAllText(Path.Combine(_webRoot.Path, "chunk-Cm625MJ-.js"), "");
		File.WriteAllText(Path.Combine(_webRoot.Path, "styles-XHTEVSOY.css"), "");
	}

	public string TrashFolder => _trash.Path;

	protected override void ConfigureWebHost(IWebHostBuilder builder)
	{
		builder.UseEnvironment("Testing");
		builder.UseWebRoot(_webRoot.Path);
		builder.UseSetting("Kura:ConfigFolder", _config.Path);
		builder.UseSetting("Kura:TrashFolder", _trash.Path);
		builder.UseSetting("Kura:DanbooruUrl", "http://127.0.0.1:1");
		builder.UseSetting("Kura:KeepSortedAfter", "00:00:00.1");
		builder.UseSetting("Kura:FileSettle", "00:00:00");
		builder.UseSetting(DesktopSession.BusSetting, "");
		builder.ConfigureServices(services => services.AddSingleton<IStartupFilter, OtherDevice.RemoteAddressFromHeader>());
	}

	protected override void Dispose(bool disposing)
	{
		base.Dispose(disposing);
		if (disposing)
		{
			_webRoot.Dispose();
			_config.Dispose();
			_trash.Dispose();
		}
	}
}
