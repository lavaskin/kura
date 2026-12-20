using System.Net;
using System.Net.Http.Json;
using System.Runtime.Versioning;
using Kura.Models;

namespace Kura.Tests.Integration;

public sealed class DeletingTests : LibraryFolderTest
{
	[Fact]
	public async Task Deleting_an_image_moves_all_its_files_to_the_trash_and_the_same_file_coming_back_is_marked_deleted_before()
	{
		string original = TestMedia.Image(LibraryFolder, "my photo.png", 1);
		Directory.CreateDirectory(Path.Combine(LibraryFolder, "copies"));
		File.Copy(original, Path.Combine(LibraryFolder, "copies", "my photo.png"));
		TestMedia.Image(LibraryFolder, "kept.png", 2);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 2);
		var photo = (await kura.Images(library.Id)).Single(i => i.FileName == "my photo.png");
		byte[] bytes = await File.ReadAllBytesAsync(original);

		var response = await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/images/delete", new DeleteImagesRequest([photo.Id]));

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(["kept.png"], (await kura.Images(library.Id)).Select(i => i.FileName));
		Assert.Equal(1, (await kura.Library(library.Id)).ImageCount);
		Assert.False(File.Exists(original));
		string trash = kura.TrashFolder;
		Assert.Equal(["my photo.2.png", "my photo.png"], Directory.GetFiles(Path.Combine(trash, "files")).Select(Path.GetFileName).Order());
		Assert.All(Directory.GetFiles(Path.Combine(trash, "files")), file => Assert.Equal(bytes, File.ReadAllBytes(file)));
		var paths = Directory.GetFiles(Path.Combine(trash, "info"))
			.Select(File.ReadAllLines)
			.Select(lines => (lines[0], lines[1], lines[2][..13]))
			.Order();
		Assert.Equal(
			[
				("[Trash Info]", $"Path={LibraryFolder}/copies/my%20photo.png", "DeletionDate="),
				("[Trash Info]", $"Path={LibraryFolder}/my%20photo.png", "DeletionDate="),
			],
			paths);
		Assert.Equal(
			HttpStatusCode.NotFound,
			(await kura.Client.GetAsync($"/api/libraries/{library.Id}/thumbnails/{photo.Sha256}")).StatusCode);

		File.Copy(Path.Combine(trash, "files", "my photo.png"), Path.Combine(LibraryFolder, "back again.png"));

		var back = (await kura.ImagesWhen(library.Id, images => images.Count == 2, "the deleted image back")).Single(i => i.FileName == "back again.png");
		Assert.Equal((photo.Sha256, true, false), (back.Sha256, back.DeletedBefore, back.Archived));

		var nothingChosen = await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/images/delete", new DeleteImagesRequest([]));
		Assert.Equal(HttpStatusCode.BadRequest, nothingChosen.StatusCode);
		Assert.False(string.IsNullOrWhiteSpace((await nothingChosen.Content.ReadFromJsonAsync<ErrorResponse>())?.Error));
	}

	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task An_image_with_a_file_kura_cant_move_to_the_trash_is_kept_saying_which_and_the_others_chosen_with_it_are_deleted()
	{
		string locked = TestMedia.Image(LibraryFolder, "locked/stuck.png", 1);
		TestMedia.Image(LibraryFolder, "free.png", 2);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 2);
		var images = await kura.Images(library.Id);
		string folder = Path.GetDirectoryName(locked)!;
		File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
		try
		{
			var stuck = images.Single(i => i.FileName == "stuck.png");
			var refused = await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/images/delete", new DeleteImagesRequest([stuck.Id]));
			Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
			Assert.Contains("locked/stuck.png", (await refused.Content.ReadFromJsonAsync<ErrorResponse>())!.Error);

			var deleted = await KuraApp.Succeeded<DeletedImagesResponse>(await kura.Client.PostAsJsonAsync(
				$"/api/libraries/{library.Id}/images/delete",
				new DeleteImagesRequest([.. images.Select(i => i.Id)])));

			Assert.Equal([images.Single(i => i.FileName == "free.png").Id], deleted.Ids);
			Assert.Contains("locked/stuck.png", deleted.Warning);
			Assert.Equal(["stuck.png"], (await kura.Images(library.Id)).Select(i => i.FileName));
			Assert.True(File.Exists(locked));
			Assert.Equal(["free.png"], Directory.GetFiles(Path.Combine(kura.TrashFolder, "files")).Select(Path.GetFileName));
			Assert.Single(Directory.GetFiles(Path.Combine(kura.TrashFolder, "info")));
		}
		finally
		{
			File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		}
	}
}
