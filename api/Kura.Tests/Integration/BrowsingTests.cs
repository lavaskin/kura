using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Kura.Data;
using Kura.Models;

namespace Kura.Tests.Integration;

public sealed class BrowsingTests : LibraryFolderTest
{
	[Fact]
	public async Task Every_sort_pages_through_every_image_once_in_its_order()
	{
		var made = new[]
		{
			TestMedia.Image(LibraryFolder, "wide.png", 1, 300, 10),
			TestMedia.Image(LibraryFolder, "square.png", 2, 100, 100),
			TestMedia.Image(LibraryFolder, "small.jpg", 3, 20, 20),
			TestMedia.AnimatedGif(LibraryFolder, "moving.gif"),
			TestMedia.Video(LibraryFolder, "clip.mp4", 1, 80, 60),
		};
		var start = new DateTime(2025, 1, 1, 12, 0, 0, DateTimeKind.Utc);
		foreach (var (file, i) in made.Select((file, i) => (file, i)))
		{
			File.SetLastWriteTimeUtc(file, start.AddDays(i * 37 % made.Length).AddTicks(i));
		}

		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, made.Length);

		var newest = await kura.Images(library.Id);
		Assert.Equal(newest.Select(i => i.Id).OrderDescending(), newest.Select(i => i.Id));
		Assert.Equal(newest.Select(i => i.Id).Order(), (await kura.Images(library.Id, "&sort=oldest")).Select(i => i.Id));
		Assert.All(newest, image => Assert.Equal(new FileInfo(Path.Combine(LibraryFolder, image.FileName)).Length, image.Size));
		Assert.All(newest, image => Assert.Equal(File.GetLastWriteTimeUtc(Path.Combine(LibraryFolder, image.FileName)), image.Modified));
		Assert.Equal(
			newest.OrderByDescending(i => i.Modified).ThenByDescending(i => i.Id).Select(i => i.FileName),
			(await kura.Images(library.Id, "&sort=modified")).Select(i => i.FileName));
		Assert.Equal(
			newest.OrderByDescending(i => i.Size).ThenByDescending(i => i.Id).Select(i => i.FileName),
			(await kura.Images(library.Id, "&sort=size")).Select(i => i.FileName));
		Assert.Equal(
			newest.OrderByDescending(i => (long)i.Width * i.Height).ThenByDescending(i => i.Id).Select(i => i.FileName),
			(await kura.Images(library.Id, "&sort=resolution")).Select(i => i.FileName));

		var shuffled = (await kura.Images(library.Id, "&sort=random&seed=7")).Select(i => i.Id).ToList();
		Assert.Equal(newest.Select(i => i.Id).Order(), shuffled.Order());
		Assert.Equal(shuffled, (await kura.Images(library.Id, "&sort=random&seed=7")).Select(i => i.Id));
		Assert.NotEqual(shuffled, (await kura.Images(library.Id, "&sort=random&seed=8")).Select(i => i.Id));
	}

	[Fact]
	public async Task The_grid_filters_by_media_type_and_by_inbox_or_archived()
	{
		TestMedia.Image(LibraryFolder, "still.png", 1);
		TestMedia.Image(LibraryFolder, "other.png", 2);
		TestMedia.AnimatedGif(LibraryFolder, "moving.gif");
		TestMedia.Video(LibraryFolder, "clip.mp4", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 4);
		var images = (await kura.Images(library.Id)).ToDictionary(i => i.FileName);

		var archiving = await kura.Client.PatchAsJsonAsync(
			$"/api/libraries/{library.Id}/images",
			new ChangeImagesRequest([images["still.png"].Id, images["clip.mp4"].Id], Archived: true, Rating: null));

		Assert.Equal(HttpStatusCode.OK, archiving.StatusCode);
		Assert.Equal(["clip.mp4"], Names(await kura.Images(library.Id, "&media=video")));
		Assert.Equal(["moving.gif", "other.png", "still.png"], Names(await kura.Images(library.Id, "&media=image&media=animation")));
		Assert.Equal(["moving.gif", "other.png"], Names(await kura.Images(library.Id, "&archived=false")));
		Assert.Equal(["clip.mp4", "still.png"], Names(await kura.Images(library.Id, "&archived=true")));
		Assert.Equal(["still.png"], Names(await kura.Images(library.Id, "&archived=true&media=image")));

		var nothingChosen = await kura.Client.PatchAsJsonAsync($"/api/libraries/{library.Id}/images", new ChangeImagesRequest([], Archived: true, Rating: null));
		Assert.Equal(HttpStatusCode.BadRequest, nothingChosen.StatusCode);
		Assert.False(string.IsNullOrWhiteSpace((await nothingChosen.Content.ReadFromJsonAsync<ErrorResponse>())?.Error));
		var unknownSort = await kura.Client.GetAsync($"/api/libraries/{library.Id}/images?sort=sideways");
		Assert.Equal(HttpStatusCode.BadRequest, unknownSort.StatusCode);
		var cursorBeforeTime = await kura.Client.GetAsync($"/api/libraries/{library.Id}/images?sort=modified&cursor=-1:1");
		Assert.Equal(HttpStatusCode.BadRequest, cursorBeforeTime.StatusCode);
		Assert.False(string.IsNullOrWhiteSpace((await cursorBeforeTime.Content.ReadFromJsonAsync<ErrorResponse>())?.Error));
	}

	[Fact]
	public async Task An_images_details_list_its_files_from_the_one_its_named_by_with_the_missing_ones_last_and_its_neighbours_in_the_grids_order()
	{
		string copy = TestMedia.Image(LibraryFolder, "b.png", 2, 200, 200);
		Directory.CreateDirectory(Path.Combine(LibraryFolder, "copies"));
		File.Copy(copy, Path.Combine(LibraryFolder, "copies", "b.png"));
		TestMedia.Image(LibraryFolder, "a.png", 1, 300, 300);
		TestMedia.Image(LibraryFolder, "c.png", 3, 100, 100);
		TestMedia.Video(LibraryFolder, "d.mp4", 1, 250, 250);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 4);
		File.Delete(copy);
		var b = (await kura.ImagesWhen(library.Id, images => images.Any(i => i.FileName == "b.png" && i.FileCount == 1), "b.png's first copy marked missing"))
			.Single(i => i.FileName == "b.png");

		var details = await kura.Details(library.Id, b.Id, "sort=resolution&media=image");

		Assert.Equal(b, details.Image);
		Assert.Equal([("copies/b.png", false), ("b.png", true)], details.Files.Select(f => (f.Path, f.Missing)));
		Assert.Equal(("a.png", "c.png"), (details.Previous?.FileName, details.Next?.FileName));
		Assert.Null(details.Remaining);
		var first = await kura.Details(library.Id, details.Previous!.Id, "sort=resolution&media=image&remaining=true");
		Assert.Equal((null, "b.png", 3), (first.Previous?.FileName, first.Next?.FileName, first.Remaining));
		var withVideos = await kura.Details(library.Id, b.Id, "sort=resolution");
		Assert.Equal("d.mp4", withVideos.Previous?.FileName);
		var notShown = await kura.Details(library.Id, withVideos.Previous!.Id, "sort=resolution&media=image&remaining=true");
		Assert.Equal(("a.png", "b.png", 2), (notShown.Previous?.FileName, notShown.Next?.FileName, notShown.Remaining));
		Assert.Equal(HttpStatusCode.NotFound, (await kura.Client.GetAsync($"/api/libraries/{library.Id}/images/999")).StatusCode);

		Directory.CreateDirectory(Path.Combine(LibraryFolder, "a"));
		File.Copy(Path.Combine(LibraryFolder, "c.png"), Path.Combine(LibraryFolder, "a", "c.png"));
		var c = (await kura.ImagesWhen(library.Id, images => images.Any(i => i.FileName == "c.png" && i.FileCount == 2), "c.png's second copy"))
			.Single(i => i.FileName == "c.png");
		Assert.Equal(["c.png", "a/c.png"], (await kura.Details(library.Id, c.Id)).Files.Select(f => f.Path));

		var missing = details.Files.Single(f => f.Missing);
		var showingMissing = await kura.Client.PostAsync($"/api/libraries/{library.Id}/files/{missing.Id}/show-in-folder", null);
		Assert.Equal(HttpStatusCode.NotFound, showingMissing.StatusCode);
		Assert.False(string.IsNullOrWhiteSpace((await showingMissing.Content.ReadFromJsonAsync<ErrorResponse>())?.Error));
		Assert.Equal(
			HttpStatusCode.NotFound,
			(await kura.Client.PostAsync($"/api/libraries/{library.Id}/files/999/show-in-folder", null)).StatusCode);
	}

	[Fact]
	public async Task An_images_file_is_served_in_byte_ranges_so_a_video_can_seek_and_under_its_name_so_a_file_dragged_out_keeps_it()
	{
		string video = TestMedia.Video(LibraryFolder, "clip.mp4", 2);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		var image = (await kura.ImagesWhen(library.Id, images => images.Count == 1, "the video")).Single();
		var request = new HttpRequestMessage(HttpMethod.Get, $"/api/libraries/{library.Id}/originals/{image.Sha256}");
		request.Headers.Range = new RangeHeaderValue(100, 199);

		var response = await kura.Client.SendAsync(request);

		Assert.Equal(HttpStatusCode.PartialContent, response.StatusCode);
		Assert.Equal("video/mp4", response.Content.Headers.ContentType?.MediaType);
		Assert.Equal((await File.ReadAllBytesAsync(video))[100..200], await response.Content.ReadAsByteArrayAsync());
		var named = await kura.Client.GetAsync($"/api/libraries/{library.Id}/originals/{image.Sha256}/{Uri.EscapeDataString("clip & co.mp4")}");
		Assert.Equal("video/mp4", named.Content.Headers.ContentType?.MediaType);
		Assert.Equal(await File.ReadAllBytesAsync(video), await named.Content.ReadAsByteArrayAsync());
		Assert.Equal(
			HttpStatusCode.NotFound,
			(await kura.Client.GetAsync($"/api/libraries/{library.Id}/originals/{new string('0', 64)}")).StatusCode);
	}

	private static List<string> Names(List<ImageResponse> images) => [.. images.Select(i => i.FileName).Order()];
}
