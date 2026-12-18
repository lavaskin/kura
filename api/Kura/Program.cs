using Kura.Http;
using Kura.Models;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddControllers(options => options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true)
	.ConfigureApiBehaviorOptions(options => options.InvalidModelStateResponseFactory = context =>
	{
		string field = context.ModelState.FirstOrDefault(entry => entry.Value?.Errors.Count > 0).Key;
		return new BadRequestObjectResult(new ErrorResponse(string.IsNullOrEmpty(field)
			? "The request couldn't be read."
			: $"The request couldn't be read ({field.TrimStart('$', '.')})."));
	});

builder.Services.AddProblemDetails();

var app = builder.Build();

app.UseExceptionHandler();
app.UseSite();
app.MapControllers();
app.MapUnknownApiPaths();
app.MapSiteFallback();

app.Run();

public partial class Program;
