using Kura.Devices;
using Kura.Http;
using Kura.Libraries;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddLibraries(builder.Configuration);
builder.AddOtherDevices();

builder.Services.AddControllers().AddApiErrors().AddApiJson();

var app = builder.Build();

app.UseApiErrors();
app.UseCrossSiteRefusal();
app.UseOtherDevices();
app.UseSite();
app.MapControllers();

app.Run();

public partial class Program;
