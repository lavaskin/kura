using System.Text.Json;
using Kura.Models;

namespace Kura.Tests.Integration;

public sealed class EventsTests : LibraryFolderTest
{
	[Fact]
	public async Task The_events_stream_sends_the_libraries_whenever_they_change()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start();
		using var request = new HttpRequestMessage(HttpMethod.Get, "/api/events");
		using var response = await kura.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
		using var events = new StreamReader(await response.Content.ReadAsStreamAsync());

		Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
		Assert.Empty(await NextEvent(events));
		var library = await kura.AddLibrary(LibraryFolder);
		var listed = await KuraApp.Eventually(() => NextEvent(events), libraries => libraries.Any(l => l.State == LibraryState.Ready), "the new library");
		Assert.Equal(library.Id, listed.Single().Id);
	}

	private static async Task<List<LibraryResponse>> NextEvent(StreamReader events)
	{
		string? line;
		while ((line = await events.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10))) is not null)
		{
			if (line.StartsWith("data: ", StringComparison.Ordinal))
			{
				return JsonSerializer.Deserialize<List<LibraryResponse>>(line["data: ".Length..], KuraApp.Json)!;
			}
		}

		throw new EndOfStreamException();
	}
}
