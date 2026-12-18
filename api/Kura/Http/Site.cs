using Microsoft.Net.Http.Headers;

namespace Kura.Http;

public static class Site
{
	private const string IndexFile = "index.html";

	public static WebApplication UseSite(this WebApplication app)
	{
		app.UseStaticFiles(SiteFiles());
		app.UseWhen(IsPageAddress, page => page
			.Use((context, next) =>
			{
				context.Request.Path = $"/{IndexFile}";
				return next(context);
			})
			.UseStaticFiles(SiteFiles()));
		return app;
	}

	private static bool IsPageAddress(HttpContext context) =>
		context.GetEndpoint() is null
		&& (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
		&& !context.Request.Path.StartsWithSegments(ApiErrors.ApiPrefix)
		&& !Path.HasExtension(context.Request.Path.Value);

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
