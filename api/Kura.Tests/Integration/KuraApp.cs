using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Kura.Desktop;
using Kura.Models;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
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
	private readonly List<HttpClient> _otherDevices = [];

	public KuraApp(
		string? configFolder = null,
		string? pauseCommand = null,
		TimeProvider? time = null,
		string? sessionBus = null,
		Action<IServiceCollection>? services = null,
		bool network = false)
	{
		_app = _factory.WithWebHostBuilder(builder =>
		{
			if (network)
			{
				builder.UseSetting("Kura:Network", "true");
			}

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
				builder.UseSetting(DesktopSession.BusSetting, sessionBus);
			}

			if (services is not null)
			{
				builder.ConfigureTestServices(services);
			}
		});
		Client = _app.CreateClient();
	}

	public HttpClient Client { get; }

	public HttpClient OtherDevice(string address = Integration.OtherDevice.Address, CookieContainer? cookies = null)
	{
		var client = _app.CreateDefaultClient(new CookieContainerHandler(cookies ?? new CookieContainer()), new Integration.OtherDevice.FromAddress(address));
		_otherDevices.Add(client);
		return client;
	}

	public T Service<T>()
		where T : notnull => _app.Services.GetRequiredService<T>();

	public Task<HttpResponseMessage> Add(string path, bool? ratings = null, bool? suggestions = null) =>
		Client.PostAsJsonAsync("/api/libraries", new AddLibraryRequest(path, ratings, suggestions));

	public async Task<LibraryResponse> AddLibrary(string path, bool? ratings = null, bool? suggestions = null)
	{
		var response = await Add(path, ratings, suggestions);
		Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
		return (await response.Content.ReadFromJsonAsync<LibraryResponse>(Json))!;
	}

	public async Task<LibraryResponse> AddIndexed(string path, int images) => await Indexed((await AddLibrary(path)).Id, images);

	public Task<HttpResponseMessage> PatchLibrary(string libraryId, ChangeLibraryRequest change) =>
		Client.PatchAsJsonAsync($"/api/libraries/{libraryId}", change, Json);

	public async Task<LibraryResponse> ChangeLibrary(string libraryId, ChangeLibraryRequest change) =>
		await Succeeded<LibraryResponse>(await PatchLibrary(libraryId, change));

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

	public async Task<List<string>> Found(string libraryId, string search) =>
		[.. (await Images(libraryId, $"&q={Uri.EscapeDataString(search)}")).Select(i => i.FileName).Order(StringComparer.Ordinal)];

	public async Task<string> SearchRefused(string libraryId, string search) =>
		await Refused(await Client.GetAsync($"/api/libraries/{libraryId}/images?q={Uri.EscapeDataString(search)}"), HttpStatusCode.BadRequest);

	public async Task<ImageDetailsResponse> Details(string libraryId, int imageId, string query = "") =>
		(await Client.GetFromJsonAsync<ImageDetailsResponse>($"/api/libraries/{libraryId}/images/{imageId}?{query}", Json))!;

	public Task<HttpResponseMessage> PatchImages(string libraryId, ChangeImagesRequest change) =>
		Client.PatchAsJsonAsync($"/api/libraries/{libraryId}/images", change, Json);

	public async Task<ChangedImagesResponse> ChangeImages(string libraryId, ChangeImagesRequest change) =>
		await Succeeded<ChangedImagesResponse>(await PatchImages(libraryId, change));

	public Task<HttpResponseMessage> PutSource(string libraryId, int imageId, string? source) =>
		Client.PutAsJsonAsync($"/api/libraries/{libraryId}/images/{imageId}/source", new SetImageSourceRequest(source), Json);

	public async Task<string?> SetSource(string libraryId, int imageId, string? source) =>
		(await Succeeded<ImageSourceResponse>(await PutSource(libraryId, imageId, source))).Source;

	public async Task PostLookUp(string libraryId) =>
		Assert.Equal(HttpStatusCode.Accepted, (await Client.PostAsync($"/api/libraries/{libraryId}/suggestions/look-up", null)).StatusCode);

	public async Task<LastLookUpResponse> LookUp(string libraryId, LastLookUpResponse? expected = null)
	{
		await PostLookUp(libraryId);
		return (await Eventually(
			() => Library(libraryId),
			l => l.LookingUp is null && l.LastLookUp is not null && (expected is null || l.LastLookUp == expected),
			"the lookup to finish")).LastLookUp!;
	}

	public Task<HttpResponseMessage> PostSet(string libraryId, MakeSetRequest request) =>
		Client.PostAsJsonAsync($"/api/libraries/{libraryId}/sets", request, Json);

	public async Task<ImageSetResponse> MakeSet(string libraryId, IReadOnlyList<int> ids) =>
		await Succeeded<ImageSetResponse>(await PostSet(libraryId, new MakeSetRequest(ids)));

	public Task<HttpResponseMessage> PatchSet(string libraryId, int setId, int imageId, int? before) =>
		Client.PatchAsJsonAsync(
			$"/api/libraries/{libraryId}/sets/{setId}",
			new MoveSetImageRequest(imageId, before),
			Json);

	public async Task<ImageSetResponse> MoveInSet(string libraryId, int setId, int imageId, int? before) =>
		await Succeeded<ImageSetResponse>(await PatchSet(libraryId, setId, imageId, before));

	public async Task<DeletedImagesResponse> DeleteImages(string libraryId, IReadOnlyList<int> ids) =>
		await Succeeded<DeletedImagesResponse>(
			await Client.PostAsJsonAsync($"/api/libraries/{libraryId}/images/delete", new DeleteImagesRequest(ids), Json));

	public async Task<RestoreImagesResponse> RestoreImages(string libraryId, IReadOnlyList<int> ids) =>
		await Succeeded<RestoreImagesResponse>(
			await Client.PostAsJsonAsync($"/api/libraries/{libraryId}/images/restore", new RestoreImagesRequest(ids), Json));

	public async Task<RemovedFromSetResponse> RemoveFromSet(string libraryId, IReadOnlyList<int> ids) =>
		await Succeeded<RemovedFromSetResponse>(
			await Client.PostAsJsonAsync($"/api/libraries/{libraryId}/sets/remove", new RemoveFromSetRequest(ids), Json));

	public async Task<List<UnreadableFileResponse>> Unreadable(string libraryId) =>
		(await Client.GetFromJsonAsync<List<UnreadableFileResponse>>($"/api/libraries/{libraryId}/unreadable", Json))!;

	public static (int Unreadable, int Ignored) UnreadableCounts(LibraryResponse library) => (library.UnreadableCount, library.IgnoredCount);

	public Task<HttpResponseMessage> IgnoreUnreadable(string libraryId, IReadOnlyList<int>? ids, bool ignored = true) =>
		Client.PatchAsJsonAsync($"/api/libraries/{libraryId}/unreadable", new ChangeUnreadableFilesRequest(ids, ignored), Json);

	public Task<HttpResponseMessage> DeleteUnreadable(string libraryId, IReadOnlyList<int>? ids) =>
		Client.PostAsJsonAsync($"/api/libraries/{libraryId}/unreadable/delete", new DeleteUnreadableFilesRequest(ids), Json);

	public Task<HttpResponseMessage> RetryUnreadable(string libraryId, IReadOnlyList<int>? ids) =>
		Client.PostAsJsonAsync($"/api/libraries/{libraryId}/unreadable/retry", new RetryUnreadableFilesRequest(ids), Json);

	public async Task<List<DuplicateResponse>> Duplicates(string libraryId) =>
		(await Client.GetFromJsonAsync<List<DuplicateResponse>>($"/api/libraries/{libraryId}/duplicates", Json))!;

	public Task<HttpResponseMessage> Keep(string libraryId, IReadOnlyList<int>? fileIds, IReadOnlyList<int>? otherIds) =>
		Client.PostAsJsonAsync($"/api/libraries/{libraryId}/duplicates/keep", new KeepFilesRequest(fileIds, otherIds), Json);

	public Task<HttpResponseMessage> KeepAll(string libraryId, IReadOnlyList<int>? fileIds) =>
		Client.PostAsJsonAsync($"/api/libraries/{libraryId}/duplicates/keep-all", new KeepAllFilesRequest(fileIds), Json);

	public async Task<List<SimilarResponse>> Similar(string libraryId) =>
		(await Client.GetFromJsonAsync<List<SimilarResponse>>($"/api/libraries/{libraryId}/similar", Json))!;

	public Task<HttpResponseMessage> KeepSimilar(string libraryId, int? keep, int? delete) =>
		Client.PostAsJsonAsync($"/api/libraries/{libraryId}/similar/keep", new KeepSimilarRequest(keep, delete), Json);

	public Task<HttpResponseMessage> NotDuplicates(string libraryId, IReadOnlyList<int>? images) =>
		Client.PostAsJsonAsync($"/api/libraries/{libraryId}/similar/not-duplicates", new NotDuplicatesRequest(images), Json);

	public Task<HttpResponseMessage> AddTag(string libraryId, int imageId, string name) =>
		Client.PostAsJsonAsync($"/api/libraries/{libraryId}/images/{imageId}/tags", new AddImageTagRequest(name), Json);

	public async Task<ImageTagsResponse> Tag(string libraryId, int imageId, string name) =>
		await Succeeded<ImageTagsResponse>(await AddTag(libraryId, imageId, name));

	public async Task<ImageTagsResponse> Untag(string libraryId, int imageId, int tagId, bool deleteIfUnused = false) =>
		await Succeeded<ImageTagsResponse>(await Client.DeleteAsync(
			$"/api/libraries/{libraryId}/images/{imageId}/tags/{tagId}{(deleteIfUnused ? "?deleteIfUnused=true" : "")}"));

	public Task<HttpResponseMessage> AddParent(string libraryId, int tagId, string name) =>
		Client.PostAsJsonAsync($"/api/libraries/{libraryId}/tags/{tagId}/parents", new AddImplicationRequest(name), Json);

	public Task<HttpResponseMessage> AddChild(string libraryId, int tagId, string name) =>
		Client.PostAsJsonAsync($"/api/libraries/{libraryId}/tags/{tagId}/children", new AddImplicationRequest(name), Json);

	public async Task Imply(string libraryId, int tagId, string parent)
	{
		var response = await AddParent(libraryId, tagId, parent);
		Assert.True(response.StatusCode == HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync());
	}

	public async Task<TagListResponse> Tags(string libraryId, string query = "") =>
		(await Client.GetFromJsonAsync<TagListResponse>($"/api/libraries/{libraryId}/tags?{query}", Json))!;

	public async Task<TagResponse> FindTag(string libraryId, string name) =>
		(await Client.GetFromJsonAsync<TagResponse>($"/api/libraries/{libraryId}/tags/find?name={Uri.EscapeDataString(name)}", Json))!;

	public async Task<TagDetailsResponse> TagDetails(string libraryId, int tagId) =>
		(await Client.GetFromJsonAsync<TagDetailsResponse>($"/api/libraries/{libraryId}/tags/{tagId}", Json))!;

	public Task<HttpResponseMessage> ChangeTag(string libraryId, int tagId, ChangeTagRequest change) =>
		Client.PatchAsJsonAsync($"/api/libraries/{libraryId}/tags/{tagId}", change, Json);

	public async Task<List<CategoryResponse>> Categories(string libraryId) =>
		(await Client.GetFromJsonAsync<List<CategoryResponse>>($"/api/libraries/{libraryId}/categories", Json))!;

	public async Task<Dictionary<string, int>> CategoryIds(string libraryId) =>
		(await Categories(libraryId)).ToDictionary(c => c.Name, c => c.Id);

	public Task<HttpResponseMessage> GetResolve(string libraryId, string name) =>
		Client.GetAsync($"/api/libraries/{libraryId}/tags/resolve?name={Uri.EscapeDataString(name)}");

	public Task<HttpResponseMessage> PostReview(string libraryId, ImportRequest request) =>
		Client.PostAsJsonAsync($"/api/libraries/{libraryId}/import/review", request, Json);

	public async Task<ImportReviewResponse> Review(string libraryId, ImportRequest? request = null) =>
		await Succeeded<ImportReviewResponse>(await PostReview(libraryId, request ?? new ImportRequest(null, null, null, null, false)));

	public Task<HttpResponseMessage> PostImport(string libraryId, ImportRequest request) =>
		Client.PostAsJsonAsync($"/api/libraries/{libraryId}/import", request, Json);

	public async Task<LibraryResponse> Import(string libraryId, ImportRequest request)
	{
		var before = (await Library(libraryId)).ImportedAt;
		var response = await PostImport(libraryId, request);
		Assert.True(response.StatusCode == HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync());
		return await Eventually(
			() => Library(libraryId),
			library => library.Importing is null && library.ImportedAt is { } at && at != before,
			"the folders imported");
	}

	public async Task<TidyResponse> TidySummary(string libraryId) =>
		(await Client.GetFromJsonAsync<TidyResponse>($"/api/libraries/{libraryId}/tidy", Json))!;

	public async Task<LibraryResponse> Tidy(string libraryId)
	{
		var response = await Client.PostAsync($"/api/libraries/{libraryId}/tidy", null);
		Assert.True(response.StatusCode == HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync());
		var tidied = await Eventually(() => Library(libraryId), library => library.Tidying is null, "the library tidied");
		Assert.True(tidied.TidyError is null, tidied.TidyError);
		return tidied;
	}

	public async Task<SnapshotListResponse> Snapshots(string libraryId) =>
		(await Client.GetFromJsonAsync<SnapshotListResponse>($"/api/libraries/{libraryId}/snapshots", Json))!;

	public Task<HttpResponseMessage> PostRestoreSnapshot(string libraryId, string fileName) =>
		Client.PostAsJsonAsync($"/api/libraries/{libraryId}/snapshots/restore", new RestoreSnapshotRequest(fileName), Json);

	public async Task<RestoredSnapshotResponse> RestoreSnapshot(string libraryId, string fileName) =>
		await Succeeded<RestoredSnapshotResponse>(await PostRestoreSnapshot(libraryId, fileName));

	public static async Task<T> Succeeded<T>(HttpResponseMessage response)
	{
		Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
		return (await response.Content.ReadFromJsonAsync<T>(Json))!;
	}

	public static async Task<string> Refused(HttpResponseMessage response, HttpStatusCode status)
	{
		string body = await response.Content.ReadAsStringAsync();
		Assert.True(response.StatusCode == status, $"Expected {status}, got {response.StatusCode}: {body}");
		string error = JsonSerializer.Deserialize<ErrorResponse>(body, Json)!.Error;
		Assert.False(string.IsNullOrWhiteSpace(error), $"{status} without saying why: {body}");
		return error;
	}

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
		foreach (var client in _otherDevices)
		{
			client.Dispose();
		}

		await _factory.DisposeAsync();
	}
}
