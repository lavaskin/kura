using Kura.Devices;
using Kura.Models;

namespace Kura.Http;

public static class OtherDevices
{
	private const string ViewOnly = "Change this on the PC kura runs on.";

	private const string SignInFirst = "Sign in to kura first.";

	public static WebApplication UseOtherDevices(this WebApplication app)
	{
		app.UseAuthentication();
		app.Use((context, next) =>
		{
			if (!context.Request.Path.StartsWithSegments(ApiErrors.ApiPrefix)
				|| Device.IsThisPc(context)
				|| context.GetEndpoint()?.Metadata.GetMetadata<OpenToOtherDevicesAttribute>() is not null)
			{
				return next(context);
			}

			string method = context.Request.Method;
			if (!HttpMethods.IsGet(method) && !HttpMethods.IsHead(method) && !HttpMethods.IsOptions(method))
			{
				return Refuse(context, StatusCodes.Status403Forbidden, ViewOnly);
			}

			return context.User.Identity?.IsAuthenticated == true
				? next(context)
				: Refuse(context, StatusCodes.Status401Unauthorized, SignInFirst);
		});
		return app;
	}

	private static Task Refuse(HttpContext context, int status, string error)
	{
		context.Response.StatusCode = status;
		return context.Response.WriteAsJsonAsync(new ErrorResponse(error));
	}
}
