using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Kura.Desktop;
using Kura.Models;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Kura.Tests.Integration;

public sealed class KuraApp : IAsyncDisposable
{
	public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
	{
		Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
	};

	private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);
	private static readonly TimeSpan PollEvery = TimeSpan.FromMilliseconds(100);

	private readonly KuraFactory _factory = new();
	private readonly WebApplicationFactory<Program> _app;

	public KuraApp(string? configFolder = null, string? pauseCommand = null, TimeProvider? time = null, string? sessionBus = null)
	{
		_app = _factory.WithWebHostBuilder(builder =>
		{
			if (configFolder is not null)
			{
				builder.UseSetting("Kura:ConfigFolder", configFolder);
			}

			if (pauseCommand is not null)
			{
				builder.UseSetting("Kura:PauseCommand", pauseCommand);
			}

			if (time is not null)
			{
				builder.ConfigureTestServices(services => services.AddSingleton(time));
			}

			if (sessionBus is not null)
			{
				builder.UseSetting(FolderPicker.SessionBusSetting, sessionBus);
			}
		});
		Client = _app.CreateClient();
	}

	public HttpClient Client { get; }

	public Task<HttpResponseMessage> Add(string path) =>
		Client.PostAsJsonAsync("/api/libraries", new AddLibraryRequest(path));

	public async Task<LibraryResponse> AddLibrary(string path)
	{
		var response = await Add(path);
		Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
		return (await response.Content.ReadFromJsonAsync<LibraryResponse>(Json))!;
	}

	public async Task<LibraryResponse> Library(string id) =>
		(await Client.GetFromJsonAsync<LibraryResponse>($"/api/libraries/{id}", Json))!;

	public string TrashFolder => _factory.TrashFolder;

	public void StopApplication() => _app.Services.GetRequiredService<IHostApplicationLifetime>().StopApplication();

	public async Task<List<ImageResponse>> Images(string libraryId, string query = "")
	{
		var images = new List<ImageResponse>();
		string? cursor = null;
		do
		{
			string from = cursor is null ? "" : $"&cursor={Uri.EscapeDataString(cursor)}";
			var page = (await Client.GetFromJsonAsync<ImagePageResponse>($"/api/libraries/{libraryId}/images?limit=2{query}{from}", Json))!;
			images.AddRange(page.Images);
			cursor = page.Next;
		}
		while (cursor is not null);

		return images;
	}

	public async Task<ImageDetailsResponse> Details(string libraryId, int imageId, string query = "") =>
		(await Client.GetFromJsonAsync<ImageDetailsResponse>($"/api/libraries/{libraryId}/images/{imageId}?{query}", Json))!;

	public async Task<List<UnreadableFileResponse>> Unreadable(string libraryId) =>
		(await Client.GetFromJsonAsync<List<UnreadableFileResponse>>($"/api/libraries/{libraryId}/unreadable", Json))!;

	public Task<LibraryResponse> Indexed(string libraryId, int images) =>
		Eventually(() => Library(libraryId), library => library.Indexing is null && library.ImageCount == images, $"{images} images indexed");

	public async Task<List<ImageResponse>> ImagesWhen(string libraryId, Func<List<ImageResponse>, bool> until, string what)
	{
		var images = await Eventually(() => Images(libraryId), until, what);
		await Indexed(libraryId, images.Count);
		return images;
	}

	public static async Task<T> Eventually<T>(Func<Task<T>> get, Func<T, bool> until, string what)
	{
		var waited = Stopwatch.StartNew();
		T value = await get();
		while (!until(value))
		{
			if (waited.Elapsed > Patience)
			{
				Assert.Fail($"Waited {Patience.TotalSeconds}s for {what}; last saw {JsonSerializer.Serialize(value, Json)}");
			}

			await Task.Delay(PollEvery);
			value = await get();
		}

		return value;
	}

	public async ValueTask DisposeAsync()
	{
		Client.Dispose();
		await _factory.DisposeAsync();
	}
}
