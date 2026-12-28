using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Kura.Tests.Integration;

public sealed class StandInDanbooru : IAsyncDisposable
{
	private readonly WebApplication _app;
	private readonly ConcurrentDictionary<string, JsonObject> _posts = new();
	private int _requests;

	private StandInDanbooru(WebApplication app) => _app = app;

	public ConcurrentQueue<string> Asked { get; } = new();

	public int Requests => Volatile.Read(ref _requests);

	public Func<int, int>? StatusFor { get; set; }

	public TimeSpan? RetryAfter { get; set; }

	public string? Html { get; set; }

	public static async Task<StandInDanbooru> StartAsync()
	{
		var builder = WebApplication.CreateEmptyBuilder(new());
		builder.WebHost.UseKestrelCore().UseUrls("http://127.0.0.1:0");
		builder.Logging.ClearProviders();
		var danbooru = new StandInDanbooru(builder.Build());
		danbooru._app.Run(danbooru.AnswerAsync);
		await danbooru._app.StartAsync();
		return danbooru;
	}

	public void Post(int id, string md5, string rating, string artist = "", string series = "", string character = "", string general = "", string? source = null) =>
		_posts[md5] = new JsonObject
		{
			["id"] = id,
			["md5"] = md5,
			["rating"] = rating,
			["source"] = source ?? $"https://example.com/{id}",
			["tag_string_artist"] = artist,
			["tag_string_copyright"] = series,
			["tag_string_character"] = character,
			["tag_string_general"] = general,
		};

	public void Use(IServiceCollection services) => services.Configure<KuraOptions>(options =>
	{
		options.DanbooruUrl = _app.Urls.Single();
		options.DanbooruEvery = TimeSpan.FromMilliseconds(1);
	});

	public ValueTask DisposeAsync() => _app.DisposeAsync();

	private async Task AnswerAsync(HttpContext context)
	{
		int request = Interlocked.Increment(ref _requests);
		string[] md5s = context.Request.Query["tags"].ToString().Split(' ')[0]["md5:".Length..].Split(',');
		int status = StatusFor?.Invoke(request) ?? StatusCodes.Status200OK;
		context.Response.StatusCode = status;
		if (status != StatusCodes.Status200OK)
		{
			if (RetryAfter is { } wait)
			{
				context.Response.Headers.RetryAfter = ((int)wait.TotalSeconds).ToString(CultureInfo.InvariantCulture);
			}

			return;
		}

		if (Html is { } html)
		{
			context.Response.ContentType = "text/html";
			await context.Response.WriteAsync(html);
			return;
		}

		foreach (string md5 in md5s)
		{
			Asked.Enqueue(md5);
		}

		await context.Response.WriteAsJsonAsync(md5s.Where(_posts.ContainsKey).Select(md5 => _posts[md5].DeepClone()));
	}
}
