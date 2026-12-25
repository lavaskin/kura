using System.Net.Http.Headers;
using System.Net.Http.Json;
using Kura.Models;

namespace Kura.Tests.Integration;

public static class Adding
{
	public static readonly DateTimeOffset StartedAt = new(2026, 12, 21, 22, 40, 0, TimeSpan.FromHours(-6));

	public static readonly ImportNameRequest Inbox = new("_tosort", true, new FolderGivesRequest([], [], Inbox: true));

	public static readonly ImportFolderRequest InboxFolder = new("_tosort", new FolderGivesRequest([], [], Inbox: true));

	public static Task<HttpResponseMessage> PostStart(KuraApp kura, string libraryId, IReadOnlyList<string>? tags = null, bool archive = false, bool makeSet = false) =>
		kura.Client.PostAsJsonAsync($"/api/libraries/{libraryId}/additions", new StartAdditionRequest(tags, archive, makeSet), KuraApp.Json);

	public static async Task<AdditionResponse> StartAsync(KuraApp kura, string libraryId, IReadOnlyList<string>? tags = null, bool archive = false, bool makeSet = false) =>
		await KuraApp.Succeeded<AdditionResponse>(await PostStart(kura, libraryId, tags, archive, makeSet));

	public static Task<HttpResponseMessage> PostFile(KuraApp kura, string libraryId, int additionId, string name, byte[] contents, string? contentType = "application/octet-stream", string? source = null)
	{
		var content = new ByteArrayContent(contents);
		if (contentType is not null)
		{
			content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
		}

		string from = source is null ? "" : $"&source={Uri.EscapeDataString(source)}";
		return kura.Client.PostAsync($"/api/libraries/{libraryId}/additions/{additionId}/files?name={Uri.EscapeDataString(name)}{from}", content);
	}

	public static async Task<AddedFileResponse> AddAsync(KuraApp kura, string libraryId, int additionId, string name, byte[] contents, string? source = null) =>
		await KuraApp.Succeeded<AddedFileResponse>(await PostFile(kura, libraryId, additionId, name, contents, source: source));

	public static async Task<AdditionResponse> BatchAsync(KuraApp kura, string libraryId, int additionId) =>
		(await kura.Client.GetFromJsonAsync<AdditionResponse>($"/api/libraries/{libraryId}/additions/{additionId}", KuraApp.Json))!;

	public static byte[] Picked(string folder, int seed) =>
		File.ReadAllBytes(TestMedia.Image(Path.Combine(folder, "picked"), $"{seed}.png", seed));
}
