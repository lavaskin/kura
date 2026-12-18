using Kura.Models;
using Microsoft.Net.Http.Headers;

namespace Kura.Http;

public static class Site
{
	private const string ApiPrefix = "/api";

	private const string IndexFile = "index.html";

	public static WebApplication UseSite(this WebApplication app)
	{
		app.UseStaticFiles(SiteFiles());
		return app;
	}

	public static WebApplication MapUnknownApiPaths(this WebApplication app)
	{
		app.Map($"{ApiPrefix}/{{**path}}", () => Results.NotFound(new ErrorResponse("There's nothing at that address.")));
		return app;
	}

	public static WebApplication MapSiteFallback(this WebApplication app)
	{
		app.MapFallbackToFile(IndexFile, SiteFiles());
		return app;
	}

	private static StaticFileOptions SiteFiles() => new()
	{
		OnPrepareResponse = context =>
		{
			if (context.File.Name == IndexFile)
			{
				context.Context.Response.Headers[HeaderNames.CacheControl] = "no-cache";
			}
		},
	};
}
