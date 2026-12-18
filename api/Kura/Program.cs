using Kura.Http;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddControllers().AddApiErrors();

var app = builder.Build();

app.UseApiErrors();
app.UseSite();
app.MapControllers();

app.Run();

public partial class Program;
