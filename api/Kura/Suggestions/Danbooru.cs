using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Kura.Data;
using Microsoft.Extensions.Options;

namespace Kura.Suggestions;

public sealed record DanbooruTag(string Name, SuggestedCategory Category);

public sealed record DanbooruPost(int Id, string? Source, Rating Rating, IReadOnlyList<DanbooruTag> Tags);

public sealed class Danbooru : IDisposable
{
	public const int HashesAtOnce = 100;

	private const string DefaultUrl = "https://danbooru.donmai.us";
	private const string UserAgent = "image-tag-lookup/1.0";
	private const int MostPosts = 200;
	private const string Fields = "id,md5,rating,source,tag_string_artist,tag_string_copyright,tag_string_character,tag_string_general";

	private static readonly TimeSpan DefaultEvery = TimeSpan.FromSeconds(1);
	private static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(2);
	private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
	private static readonly int[] WaitsBeforeTryingAgain = [5, 30];
	private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

	private readonly SemaphoreSlim _asking = new(1, 1);
	private readonly HttpClient _http = new() { Timeout = Timeout };
	private readonly string _url;
	private readonly TimeSpan _every;
	private readonly TimeProvider _time;
	private readonly ILogger<Danbooru> _logger;
	private long? _askedAt;

	public Danbooru(IOptions<KuraOptions> options, TimeProvider time, ILogger<Danbooru> logger)
	{
		_url = string.IsNullOrWhiteSpace(options.Value.DanbooruUrl) ? DefaultUrl : options.Value.DanbooruUrl.TrimEnd('/');
		_every = options.Value.DanbooruEvery ?? DefaultEvery;
		_time = time;
		_logger = logger;
		_http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
	}

	public async Task<IReadOnlyDictionary<string, DanbooruPost>> FindAsync(IReadOnlyCollection<string> md5s, CancellationToken cancellation)
	{
		string tags = Uri.EscapeDataString($"md5:{string.Join(',', md5s)} status:any");
		var address = new Uri($"{_url}/posts.json?limit={MostPosts}&only={Fields}&tags={tags}");
		await _asking.WaitAsync(cancellation);
		try
		{
			for (int tried = 0; ; tried++)
			{
				var (posts, wait, problem) = await AskAsync(address, cancellation);
				if (posts is not null)
				{
					return posts.Where(post => post.Md5 is not null).DistinctBy(post => post.Md5).ToDictionary(post => post.Md5!, Read, StringComparer.Ordinal);
				}

				if (wait is null || tried == WaitsBeforeTryingAgain.Length)
				{
					throw problem!;
				}

				var least = _every * WaitsBeforeTryingAgain[tried];
				var waiting = wait > LongestWait ? LongestWait : wait > least ? wait.Value : least;
				_logger.LogWarning(problem, "Danbooru didn't answer a lookup, so kura asks again in {Wait}", waiting);
				await Task.Delay(waiting, _time, cancellation);
			}
		}
		finally
		{
			_asking.Release();
		}
	}

	public void Dispose()
	{
		_http.Dispose();
		_asking.Dispose();
	}

	private async Task<(List<Post>? Posts, TimeSpan? Wait, DanbooruException? Problem)> AskAsync(Uri address, CancellationToken cancellation)
	{
		if (_askedAt is { } askedAt && _every - _time.GetElapsedTime(askedAt) is { Ticks: > 0 } early)
		{
			await Task.Delay(early, _time, cancellation);
		}

		_askedAt = _time.GetTimestamp();
		try
		{
			using var response = await _http.GetAsync(address, cancellation);
			if (!response.IsSuccessStatusCode)
			{
				bool passing = response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500;
				return (
					null,
					passing ? RetryAfter(response.Headers) : null,
					new DanbooruException(passing ? "Danbooru is too busy to answer." : $"Danbooru refused to answer ({(int)response.StatusCode})."));
			}

			return (await response.Content.ReadFromJsonAsync<List<Post>>(Json, cancellation) ?? [], null, null);
		}
		catch (Exception e) when (e is JsonException or NotSupportedException)
		{
			return (null, null, new DanbooruException("Danbooru answered with something kura can't read.", e));
		}
		catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException && !cancellation.IsCancellationRequested)
		{
			return (null, TimeSpan.Zero, new DanbooruException("kura couldn't reach Danbooru.", e));
		}
	}

	private TimeSpan RetryAfter(HttpResponseHeaders headers) =>
		headers.RetryAfter?.Delta is { } delta ? delta
		: headers.RetryAfter?.Date is { } at && at - _time.GetUtcNow() is { Ticks: > 0 } until ? until
		: TimeSpan.Zero;

	private static DanbooruPost Read(Post post) => new(
		post.Id,
		string.IsNullOrWhiteSpace(post.Source) ? null : post.Source.Trim(),
		post.Rating switch
		{
			"g" => Rating.General,
			"s" => Rating.Sensitive,
			"q" => Rating.Questionable,
			"e" => Rating.Explicit,
			_ => Rating.Unrated,
		},
		[
			.. Tags(post.TagStringArtist, SuggestedCategory.Artist),
			.. Tags(post.TagStringCopyright, SuggestedCategory.Series),
			.. Tags(post.TagStringCharacter, SuggestedCategory.Character),
			.. Tags(post.TagStringGeneral, SuggestedCategory.General),
		]);

	private static IEnumerable<DanbooruTag> Tags(string? names, SuggestedCategory category) =>
		(names ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(name => new DanbooruTag(name, category));

	private sealed record Post(
		int Id,
		string? Md5,
		string? Rating,
		string? Source,
		string? TagStringArtist,
		string? TagStringCopyright,
		string? TagStringCharacter,
		string? TagStringGeneral);
}
