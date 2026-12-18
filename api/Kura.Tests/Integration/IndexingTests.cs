using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using Kura.Data;
using Kura.Models;

namespace Kura.Tests.Integration;

public sealed class IndexingTests : IAsyncLifetime
{
	private readonly TempFolder _library = new();
	private readonly TempFolder _config = new();
	private readonly List<KuraApp> _apps = [];

	[Fact]
	public async Task Every_kind_of_file_kura_reads_is_indexed_into_the_inbox_and_anything_else_is_left_alone()
	{
		string png = TestMedia.Image(_library.Path, "large.png", 1, 1024, 600);
		TestMedia.Image(_library.Path, "photo.jpg", 2);
		TestMedia.Image(_library.Path, "sub/deeper/still.webp", 3);
		TestMedia.Image(_library.Path, "still.avif", 4);
		TestMedia.AnimatedGif(_library.Path, "moving.gif");
		TestMedia.Bitmap(_library.Path, "old.bmp", 40, 30);
		TestMedia.Video(_library.Path, "clip.mp4", 2, 80, 60);
		File.WriteAllText(Path.Combine(_library.Path, "notes.txt"), "not an image");
		TestMedia.Image(_library.Path, ".hidden/secret.png", 5);
		var kura = Start();

		var library = await kura.AddLibrary(_library.Path);
		await kura.Indexed(library.Id, 7);

		var images = (await kura.Images(library.Id)).ToDictionary(i => i.FileName);
		Assert.Equal(["clip.mp4", "large.png", "moving.gif", "old.bmp", "photo.jpg", "still.avif", "still.webp"], images.Keys.Order());
		Assert.All(images.Values, image => Assert.False(image.Archived));
		Assert.Equal((1024, 600, MediaType.Image), (images["large.png"].Width, images["large.png"].Height, images["large.png"].MediaType));
		Assert.Equal(MediaType.Animation, images["moving.gif"].MediaType);
		Assert.Equal((40, 30, MediaType.Image), (images["old.bmp"].Width, images["old.bmp"].Height, images["old.bmp"].MediaType));
		Assert.Equal((80, 60, MediaType.Video), (images["clip.mp4"].Width, images["clip.mp4"].Height, images["clip.mp4"].MediaType));
		Assert.Equal(2, images["clip.mp4"].DurationSeconds!.Value, 0.2);
		byte[] bytes = await File.ReadAllBytesAsync(png);
		Assert.Equal(
			(Convert.ToHexStringLower(SHA256.HashData(bytes)), Convert.ToHexStringLower(MD5.HashData(bytes))),
			(images["large.png"].Sha256, images["large.png"].Md5));
	}

	[Fact]
	public async Task A_thumbnail_is_a_webp_that_fits_within_512_and_never_changes()
	{
		TestMedia.Image(_library.Path, "wide.png", 1, 1024, 600);
		var kura = Start();
		var library = await kura.AddLibrary(_library.Path);
		var image = (await kura.ImagesWhen(library.Id, images => images.Count == 1, "the image")).Single();

		var response = await kura.Client.GetAsync($"/api/libraries/{library.Id}/thumbnails/{image.Sha256}");

		Assert.Equal("image/webp", response.Content.Headers.ContentType?.MediaType);
		Assert.True(response.Headers.CacheControl?.Extensions.Contains(new NameValueHeaderValue("immutable")));
		using var thumbnail = NetVips.Image.NewFromBuffer(await response.Content.ReadAsByteArrayAsync());
		Assert.Equal((512, 300), (thumbnail.Width, thumbnail.Height));
	}

	[Fact]
	public async Task The_grid_is_newest_first()
	{
		var kura = Start();
		var library = await kura.AddLibrary(_library.Path);
		TestMedia.Image(_library.Path, "first.png", 1);
		await kura.ImagesWhen(library.Id, images => images.Count == 1, "the first image");
		TestMedia.Image(_library.Path, "second.png", 2);
		TestMedia.Image(_library.Path, "third.png", 3);

		var images = await kura.ImagesWhen(library.Id, images => images.Count == 3, "all three images");

		Assert.Equal("first.png", images[^1].FileName);
		Assert.True(images[0].Id > images[1].Id && images[1].Id > images[2].Id);
	}

	[Fact]
	public async Task A_file_added_while_kura_watches_the_folder_appears_within_a_few_seconds()
	{
		TestMedia.Image(_library.Path, "already.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(_library.Path);
		await kura.Indexed(library.Id, 1);

		TestMedia.Image(_library.Path, "new folder/arrived.png", 2);

		var images = await kura.ImagesWhen(library.Id, images => images.Count == 2, "the new file");
		Assert.Equal("arrived.png", images[0].FileName);
	}

	[Fact]
	public async Task A_moved_and_renamed_file_keeps_its_image()
	{
		string original = TestMedia.Image(_library.Path, "inbox/IMG_0001.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(_library.Path);
		var before = (await kura.ImagesWhen(library.Id, images => images.Count == 1, "the image")).Single();

		Directory.CreateDirectory(Path.Combine(_library.Path, "sorted"));
		File.Move(original, Path.Combine(_library.Path, "sorted", "renamed.png"));

		var after = (await kura.ImagesWhen(library.Id, images => images.SingleOrDefault()?.FileName == "renamed.png", "the renamed file")).Single();
		Assert.Equal(before.Id, after.Id);
		Assert.Empty(await kura.Unreadable(library.Id));
	}

	[Fact]
	public async Task An_image_whose_files_are_all_gone_leaves_the_grid_and_comes_back_with_a_copy()
	{
		string original = TestMedia.Image(_library.Path, "only.png", 1);
		byte[] contents = await File.ReadAllBytesAsync(original);
		var kura = Start();
		var library = await kura.AddLibrary(_library.Path);
		var image = (await kura.ImagesWhen(library.Id, images => images.Count == 1, "the image")).Single();

		File.Delete(original);
		await kura.ImagesWhen(library.Id, images => images.Count == 0, "the image to leave the grid");
		await File.WriteAllBytesAsync(Path.Combine(_library.Path, "restored.png"), contents);

		var restored = (await kura.ImagesWhen(library.Id, images => images.Count == 1, "the copy")).Single();
		Assert.Equal((image.Id, "restored.png"), (restored.Id, restored.FileName));
	}

	[Fact]
	public async Task A_file_whose_contents_change_becomes_the_image_of_its_new_contents()
	{
		TestMedia.Image(_library.Path, "changing.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(_library.Path);
		var before = (await kura.ImagesWhen(library.Id, images => images.Count == 1, "the image")).Single();

		TestMedia.Image(_library.Path, "changing.png", 2, 80, 60);

		var after = (await kura.ImagesWhen(library.Id, images => images.SingleOrDefault()?.Id != before.Id, "the new contents")).Single();
		Assert.Equal((80, 60), (after.Width, after.Height));
	}

	[Fact]
	public async Task A_file_kura_cant_read_is_listed_with_the_reason_and_indexing_carries_on()
	{
		TestMedia.Image(_library.Path, "fine.png", 1);
		string cutOff = TestMedia.Truncated(_library.Path, "cut-off.png", 2);
		TestMedia.Garbage(_library.Path, "garbage.jpg");
		File.WriteAllBytes(Path.Combine(_library.Path, "empty.webp"), []);
		var kura = Start();

		var library = await kura.AddLibrary(_library.Path);
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l is { Indexing: null, ImageCount: 1, UnreadableCount: 3 }, "one image and three unreadable files");

		var unreadable = await kura.Unreadable(library.Id);
		Assert.Equal(["cut-off.png", "empty.webp", "garbage.jpg"], unreadable.Select(f => f.Path));
		Assert.All(unreadable, file => Assert.False(string.IsNullOrWhiteSpace(file.Reason)));

		TestMedia.Image(_library.Path, "cut-off.png", 2, 256, 256);
		await kura.ImagesWhen(library.Id, images => images.Count == 2, "the mended file");
		Assert.Equal(["empty.webp", "garbage.jpg"], (await kura.Unreadable(library.Id)).Select(f => f.Path));
		Assert.True(File.Exists(cutOff));
	}

	[Fact]
	public async Task Reopening_a_folder_picks_up_its_database_as_it_is()
	{
		TestMedia.Image(_library.Path, "a.png", 1);
		TestMedia.Image(_library.Path, "b.png", 2);
		var kura = Start();
		var library = await kura.AddLibrary(_library.Path);
		var before = await kura.ImagesWhen(library.Id, images => images.Count == 2, "both images");
		await kura.Client.DeleteAsync($"/api/libraries/{library.Id}");

		var reopened = await kura.AddLibrary(_library.Path);

		var after = await kura.ImagesWhen(reopened.Id, images => images.Count == 2, "both images again");
		Assert.Equal(before.Select(i => (i.Id, i.Sha256)), after.Select(i => (i.Id, i.Sha256)));
	}

	[Fact]
	public async Task Changes_made_while_kura_wasnt_running_are_caught_when_it_starts()
	{
		string moving = TestMedia.Image(_library.Path, "moving.png", 1);
		string leaving = TestMedia.Image(_library.Path, "leaving.png", 2);
		var first = Start();
		var library = await first.AddLibrary(_library.Path);
		var before = (await first.ImagesWhen(library.Id, images => images.Count == 2, "both images")).ToDictionary(i => i.FileName);
		await first.DisposeAsync();
		_apps.Remove(first);

		File.Move(moving, Path.Combine(_library.Path, "moved.png"));
		File.Delete(leaving);
		TestMedia.Image(_library.Path, "arrived.png", 3);
		var second = Start();

		var after = (await second.ImagesWhen(library.Id, images => images.Count == 2 && images.Any(i => i.FileName == "arrived.png"), "the changes")).ToDictionary(i => i.FileName);
		Assert.Equal(["arrived.png", "moved.png"], after.Keys.Order());
		Assert.Equal(before["moving.png"].Id, after["moved.png"].Id);
	}

	[Fact]
	public async Task Nothing_is_indexed_while_the_pause_command_says_to_wait()
	{
		string waiting = Path.Combine(_config.Path, "game-running");
		File.WriteAllText(waiting, "");
		TestMedia.Image(_library.Path, "a.png", 1);
		var kura = Start($"test -e '{waiting}'");

		var library = await kura.AddLibrary(_library.Path);
		library = await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Indexing?.Paused == true, "indexing to pause");

		Assert.Equal(0, library.ImageCount);
		File.Delete(waiting);
		await kura.Indexed(library.Id, 1);
	}

	[Fact]
	public async Task The_events_stream_sends_the_libraries_whenever_they_change()
	{
		TestMedia.Image(_library.Path, "a.png", 1);
		var kura = Start();
		using var request = new HttpRequestMessage(HttpMethod.Get, "/api/events");
		using var response = await kura.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
		using var events = new StreamReader(await response.Content.ReadAsStreamAsync());

		Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
		Assert.Empty(await NextEvent(events));
		var library = await kura.AddLibrary(_library.Path);
		var listed = await KuraApp.Eventually(() => NextEvent(events), libraries => libraries.Any(l => l.State == LibraryState.Ready), "the new library");
		Assert.Equal(library.Id, listed.Single().Id);
	}

	public Task InitializeAsync() => Task.CompletedTask;

	public async Task DisposeAsync()
	{
		foreach (var app in _apps)
		{
			await app.DisposeAsync();
		}

		_library.Dispose();
		_config.Dispose();
	}

	private KuraApp Start(string? pauseCommand = null)
	{
		var app = new KuraApp(_config.Path, pauseCommand);
		_apps.Add(app);
		return app;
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
