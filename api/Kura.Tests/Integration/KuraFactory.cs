using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Kura.Tests.Integration;

public sealed class KuraFactory : WebApplicationFactory<Program>
{
	public const string IndexMarker = "kura-test-index";

	private readonly TempFolder _webRoot = new();
	private readonly TempFolder _config = new();

	public KuraFactory()
	{
		File.WriteAllText(Path.Combine(_webRoot.Path, "index.html"), $"<!doctype html><title>{IndexMarker}</title>");
	}

	protected override void ConfigureWebHost(IWebHostBuilder builder)
	{
		builder.UseEnvironment("Testing");
		builder.UseWebRoot(_webRoot.Path);
		builder.UseSetting("Kura:ConfigFolder", _config.Path);
	}

	protected override void Dispose(bool disposing)
	{
		base.Dispose(disposing);
		if (disposing)
		{
			_webRoot.Dispose();
			_config.Dispose();
		}
	}
}
