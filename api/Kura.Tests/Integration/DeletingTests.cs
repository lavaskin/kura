using System.Net;
using System.Net.Http.Json;
using System.Runtime.Versioning;
using System.Text;
using Kura.Desktop;
using Kura.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Kura.Tests.Integration;

public sealed class DeletingTests : LibraryFolderTest
{
	private static readonly TimeSpan LongerThanADeleteTakes = TimeSpan.FromSeconds(2);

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

	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task A_delete_that_cant_be_saved_puts_back_every_file_it_moved_regression_an_image_kept_for_one_stuck_file_lost_its_others_to_the_trash()
	{
		string free = TestMedia.Image(LibraryFolder, "a free copy.png", 1);
		string locked = Path.Combine(LibraryFolder, "locked", "stuck.png");
		Directory.CreateDirectory(Path.GetDirectoryName(locked)!);
		File.Copy(free, locked);
		string other = TestMedia.Image(LibraryFolder, "other.png", 2);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		var images = await kura.ImagesWhen(library.Id, list => list.Count == 2 && list.Any(i => i.FileCount == 2), "both images indexed");
		RunSql("CREATE TRIGGER failing BEFORE UPDATE ON file BEGIN SELECT RAISE(ABORT, 'failing on purpose'); END;");
		string folder = Path.GetDirectoryName(locked)!;
		File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
		try
		{
			var failed = await Delete(kura, library.Id, [.. images.Select(i => i.Id)]);

			Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
			Assert.True(File.Exists(free));
			Assert.True(File.Exists(locked));
			Assert.True(File.Exists(other));
			Assert.Empty(Directory.GetFiles(Path.Combine(kura.TrashFolder, "files")));
		}
		finally
		{
			File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		}
	}

	[Fact]
	public async Task A_second_delete_of_the_same_images_waits_for_the_first_which_brings_them_all_back_regression_two_at_once_remembered_them_without_their_files()
	{
		TestMedia.Image(LibraryFolder, "hu tao.png", 1);
		TestMedia.Image(LibraryFolder, "raiden.png", 2);
		TestMedia.Image(LibraryFolder, "kept.png", 3);
		var kura = Start(services: services => services.AddSingleton<Trash, WaitingTrash>());
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 3);
		var chosen = (await kura.Images(library.Id)).Where(i => i.FileName != "kept.png").OrderBy(i => i.Id).ToList();
		int[] ids = [.. chosen.Select(i => i.Id)];
		foreach (int id in ids)
		{
			await kura.Tag(library.Id, id, "long_hair");
		}

		var trash = (WaitingTrash)kura.Service<Trash>();
		trash.HoldAfter(ids.Length);
		Task<HttpResponseMessage> first;
		Task<HttpResponseMessage> second;
		try
		{
			first = Delete(kura, library.Id, ids);
			await trash.Holding;
			second = Delete(kura, library.Id, ids);
			await Task.WhenAny(second, Task.Delay(LongerThanADeleteTakes));
		}
		finally
		{
			trash.Release();
		}

		Assert.Equal(ids, (await KuraApp.Succeeded<DeletedImagesResponse>(await first)).Ids);
		var again = await KuraApp.Succeeded<DeletedImagesResponse>(await second);
		Assert.Empty(again.Ids);
		Assert.Null(again.Warning);

		var restored = await KuraApp.Succeeded<RestoreImagesResponse>(await kura.Client.PostAsJsonAsync(
			$"/api/libraries/{library.Id}/images/restore",
			new RestoreImagesRequest(ids)));

		Assert.Null(restored.Warning);
		Assert.Equal(["hu tao.png", "kept.png", "raiden.png"], (await kura.Images(library.Id)).Select(i => i.FileName).Order());
		foreach (var image in chosen)
		{
			Assert.True(File.Exists(Path.Combine(LibraryFolder, image.FileName)));
			Assert.Equal(["long_hair"], (await kura.Details(library.Id, image.Id)).Tags.Select(t => t.Name));
		}

		Assert.Empty(Directory.GetFiles(Path.Combine(kura.TrashFolder, "files")));
	}

	[Fact]
	public async Task Deleting_and_restoring_files_with_250_byte_names_succeeds_and_keeps_their_full_paths_in_trashinfo_regression_trashinfo_exceeded_255_bytes()
	{
		string longName = $"{new string('a', 246)}.png";
		string original = TestMedia.Image(LibraryFolder, longName, 1);
		Directory.CreateDirectory(Path.Combine(LibraryFolder, "copies"));
		string copy = Path.Combine(LibraryFolder, "copies", longName);
		File.Copy(original, copy);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		var image = (await kura.ImagesWhen(library.Id, list => list.Count == 1 && list[0].FileCount == 2, "both copies indexed")).Single();

		var deleted = await KuraApp.Succeeded<DeletedImagesResponse>(await Delete(kura, library.Id, [image.Id]));

		Assert.Equal([image.Id], deleted.Ids);
		Assert.Null(deleted.Warning);
		Assert.False(File.Exists(original));
		Assert.False(File.Exists(copy));
		string[] trashedFiles = Directory.GetFiles(Path.Combine(kura.TrashFolder, "files"));
		string[] trashInfos = Directory.GetFiles(Path.Combine(kura.TrashFolder, "info"));
		Assert.Equal(2, trashedFiles.Length);
		Assert.Equal(2, trashInfos.Length);
		Assert.All(trashedFiles, path => Assert.True(Encoding.UTF8.GetByteCount(Path.GetFileName(path)) <= 245));
		Assert.All(trashInfos, path => Assert.True(Encoding.UTF8.GetByteCount(Path.GetFileName(path)) <= 255));
		Assert.Equal(
			[$"Path={LibraryFolder}/{longName}", $"Path={LibraryFolder}/copies/{longName}"],
			trashInfos.Select(path => File.ReadAllLines(path)[1]).Order(StringComparer.Ordinal));

		var restored = await KuraApp.Succeeded<RestoreImagesResponse>(await kura.Client.PostAsJsonAsync(
			$"/api/libraries/{library.Id}/images/restore",
			new RestoreImagesRequest([image.Id])));

		Assert.Null(restored.Warning);
		Assert.True(File.Exists(original));
		Assert.True(File.Exists(copy));
		Assert.Empty(Directory.GetFiles(Path.Combine(kura.TrashFolder, "files")));
		Assert.Empty(Directory.GetFiles(Path.Combine(kura.TrashFolder, "info")));
	}

	private static Task<HttpResponseMessage> Delete(KuraApp kura, string libraryId, IReadOnlyList<int> ids) =>
		kura.Client.PostAsJsonAsync($"/api/libraries/{libraryId}/images/delete", new DeleteImagesRequest(ids));
}
