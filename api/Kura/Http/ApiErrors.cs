using Kura.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Kura.Http;

public static class ApiErrors
{
	internal const string ApiPrefix = "/api";

	private const string Unexpected = "Couldn't do that: something went wrong in kura.";

	public static IMvcBuilder AddApiErrors(this IMvcBuilder mvc) => mvc
		.AddMvcOptions(options =>
		{
			options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
			options.Filters.Add<Refusals>();
		})
		.ConfigureApiBehaviorOptions(options =>
		{
			options.SuppressMapClientErrors = true;
			options.InvalidModelStateResponseFactory = context =>
			{
				string field = context.ModelState.FirstOrDefault(entry => entry.Value?.Errors.Count > 0).Key;
				return new BadRequestObjectResult(new ErrorResponse(CouldntRead(field?.TrimStart('$', '.'))));
			};
		});

	public static WebApplication UseApiErrors(this WebApplication app)
	{
		app.UseExceptionHandler(new ExceptionHandlerOptions
		{
			ExceptionHandler = context => context.Response.WriteAsJsonAsync(new ErrorResponse(Unexpected)),
		});
		app.UseStatusCodePages(context =>
		{
			var http = context.HttpContext;
			return http.Request.Path.StartsWithSegments(ApiPrefix)
				? http.Response.WriteAsJsonAsync(new ErrorResponse(MessageFor(http.Response.StatusCode, http.Request.Method)))
				: Task.CompletedTask;
		});
		return app;
	}

	internal static string CouldntRead(string? field) => string.IsNullOrEmpty(field)
		? "The request couldn't be read."
		: $"The request couldn't be read ({field}).";

	private static string MessageFor(int status, string method) => status switch
	{
		StatusCodes.Status404NotFound => "There's nothing at that address.",
		StatusCodes.Status405MethodNotAllowed => $"That address doesn't take a {method} request.",
		StatusCodes.Status415UnsupportedMediaType => CouldntRead(null),
		_ => Unexpected,
	};

	private sealed class Refusals : IExceptionFilter
	{
		public void OnException(ExceptionContext context)
		{
			if (context.Exception is RefusedException refused)
			{
				context.Result = new ObjectResult(new ErrorResponse(refused.Message)) { StatusCode = refused.Status };
				context.ExceptionHandled = true;
			}
		}
	}
}
