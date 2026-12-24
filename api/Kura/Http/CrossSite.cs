using Kura.Models;

namespace Kura.Http;

public static class CrossSite
{
	private const string FetchSite = "Sec-Fetch-Site";

	private const string Refusal = "kura takes changes only from its own pages.";

	public static WebApplication UseCrossSiteRefusal(this WebApplication app)
	{
		app.Use((context, next) =>
		{
			if (!IsChangeFromAnotherSite(context.Request))
			{
				return next(context);
			}

			context.Response.StatusCode = StatusCodes.Status403Forbidden;
			return context.Response.WriteAsJsonAsync(new ErrorResponse(Refusal));
		});
		return app;
	}

	private static bool IsChangeFromAnotherSite(HttpRequest request)
	{
		if (!request.Path.StartsWithSegments(ApiErrors.ApiPrefix)
			|| HttpMethods.IsGet(request.Method)
			|| HttpMethods.IsHead(request.Method)
			|| HttpMethods.IsOptions(request.Method))
		{
			return false;
		}

		string? site = request.Headers[FetchSite];
		if (!string.IsNullOrEmpty(site))
		{
			return site is not ("same-origin" or "none");
		}

		string? origin = request.Headers.Origin;
		return origin is not null
			&& !string.Equals(origin, $"{request.Scheme}://{request.Host}", StringComparison.OrdinalIgnoreCase);
	}
}
