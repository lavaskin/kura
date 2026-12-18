using System.Net.Http.Headers;
using System.Security.Cryptography;
using Kura.Data;

namespace Kura.Tests.Integration;

public sealed class IndexingTests : LibraryFolderTest
{
	[Fact]
	public async Task Every_kind_of_file_kura_reads_is_indexed_into_the_inbox_and_anything_else_is_left_alone()
	{
		string png = TestMedia.Image(LibraryFolder, "large.png", 1, 1024, 600);
		TestMedia.Image(LibraryFolder, "photo.jpg", 2);
		TestMedia.Image(LibraryFolder, "sub/deeper/still.webp", 3);
		TestMedia.Image(LibraryFolder, "still.avif", 4);
		TestMedia.AnimatedGif(LibraryFolder, "moving.gif");
		TestMedia.AnimatedAvif(LibraryFolder, "moving.avif");
		TestMedia.Bitmap(LibraryFolder, "old.bmp", 40, 30);
		TestMedia.Video(LibraryFolder, "clip.mp4", 2, 80, 60);
		File.WriteAllText(Path.Combine(LibraryFolder, "notes.txt"), "not an image");
		TestMedia.Image(LibraryFolder, ".hidden/secret.png", 5);
		TestMedia.Image(LibraryFolder, ".dotfile.png", 6);
		string outside = TestMedia.Image(ConfigFolder, "outside/elsewhere.png", 7);
		File.CreateSymbolicLink(Path.Combine(LibraryFolder, "linked.png"), outside);
		Directory.CreateSymbolicLink(Path.Combine(LibraryFolder, "linked folder"), Path.GetDirectoryName(outside)!);
		var kura = Start();

		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 8);

		var images = (await kura.Images(library.Id)).ToDictionary(i => i.FileName);
		Assert.Equal(["clip.mp4", "large.png", "moving.avif", "moving.gif", "old.bmp", "photo.jpg", "still.avif", "still.webp"], images.Keys.Order());
		Assert.Empty(await kura.Unreadable(library.Id));
		Assert.All(images.Values, image => Assert.False(image.Archived));
		Assert.Equal((1024, 600, MediaType.Image), (images["large.png"].Width, images["large.png"].Height, images["large.png"].MediaType));
		Assert.Equal(MediaType.Animation, images["moving.gif"].MediaType);
		Assert.Equal((64, 48, MediaType.Animation), (images["moving.avif"].Width, images["moving.avif"].Height, images["moving.avif"].MediaType));
		Assert.Equal(MediaType.Image, images["still.avif"].MediaType);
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
		TestMedia.Image(LibraryFolder, "wide.png", 1, 1024, 600);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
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
		var library = await kura.AddLibrary(LibraryFolder);
		TestMedia.Image(LibraryFolder, "first.png", 1);
		await kura.ImagesWhen(library.Id, images => images.Count == 1, "the first image");
		TestMedia.Image(LibraryFolder, "second.png", 2);
		TestMedia.Image(LibraryFolder, "third.png", 3);

		var images = await kura.ImagesWhen(library.Id, images => images.Count == 3, "all three images");

		Assert.Equal("first.png", images[^1].FileName);
		Assert.True(images[0].Id > images[1].Id && images[1].Id > images[2].Id);
	}
}
