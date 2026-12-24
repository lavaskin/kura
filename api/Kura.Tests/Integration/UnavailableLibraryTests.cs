using System.Net;
using Kura.Models;

namespace Kura.Tests.Integration;

public sealed class UnavailableLibraryTests : LibraryFolderTest
{
	[Fact]
	public async Task A_library_whose_folder_goes_while_kura_runs_is_unavailable_and_opens_again_once_it_is_back()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		string elsewhere = $"{LibraryFolder}-elsewhere";

		Directory.Move(LibraryFolder, elsewhere);
		try
		{
			var gone = await KuraApp.Eventually(() => kura.Library(library.Id), l => l.State == LibraryState.Unavailable, "the library to be unavailable");
			Assert.Contains(LibraryFolder, gone.Error);
			Assert.Equal(HttpStatusCode.Conflict, (await kura.Client.GetAsync($"/api/libraries/{library.Id}/images")).StatusCode);
		}
		finally
		{
			Directory.Move(elsewhere, LibraryFolder);
		}

		Assert.Single(await kura.Images(library.Id));
		Assert.Equal(LibraryState.Ready, (await kura.Library(library.Id)).State);
	}

	[Fact]
	public async Task A_library_whose_kura_folder_has_gone_when_kura_starts_is_unavailable_rather_than_started_again_empty()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var first = Start();
		var library = await first.AddLibrary(LibraryFolder);
		await first.Indexed(library.Id, 1);
		await StopAsync(first);
		string kuraFolder = Path.Combine(LibraryFolder, ".kura");
		Directory.Delete(kuraFolder, recursive: true);

		var second = Start();

		var unavailable = await KuraApp.Eventually(() => second.Library(library.Id), l => l.State == LibraryState.Unavailable, "the library to be unavailable");
		Assert.Contains(".kura", unavailable.Error);
		Assert.Equal(HttpStatusCode.Conflict, (await second.Client.GetAsync($"/api/libraries/{library.Id}/images")).StatusCode);
		Assert.False(Directory.Exists(kuraFolder));
	}

	[Fact]
	public async Task Reopening_a_library_after_replacing_its_folder_reads_the_replacement_database_regression_pooled_connections_kept_old_inode()
	{
		TestMedia.Image(LibraryFolder, "old.png", 1);
		using var replacement = new TempFolder();
		string replacementFolder = Directory.CreateDirectory(Path.Combine(replacement.Path, "replacement")).FullName;
		TestMedia.Image(replacementFolder, "fresh.png", 2);

		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		int oldImage = (await kura.ImagesWhen(library.Id, images => images.Count == 1, "the original image")).Single().Id;
		await kura.Tag(library.Id, oldImage, "old_tag");

		var prepared = await kura.AddLibrary(replacementFolder);
		int freshImage = (await kura.ImagesWhen(prepared.Id, images => images.Count == 1, "the replacement image")).Single().Id;
		await kura.Tag(prepared.Id, freshImage, "fresh_tag");
		Assert.Equal(HttpStatusCode.NoContent, (await kura.Client.DeleteAsync($"/api/libraries/{prepared.Id}")).StatusCode);

		string elsewhere = $"{LibraryFolder}-elsewhere";
		Directory.Move(LibraryFolder, elsewhere);
		try
		{
			await KuraApp.Eventually(() => kura.Library(library.Id), l => l.State == LibraryState.Unavailable, "the library to be unavailable");
			Directory.Move(replacementFolder, LibraryFolder);

			var images = await kura.Images(library.Id);
			Assert.Equal(["fresh.png"], images.Select(i => i.FileName));
			Assert.Equal(["fresh_tag"], (await kura.Tags(library.Id)).Tags.Select(t => t.Name));
			Assert.Equal(LibraryState.Ready, (await kura.Library(library.Id)).State);
		}
		finally
		{
			if (Directory.Exists(elsewhere))
			{
				Directory.Delete(elsewhere, recursive: true);
			}
		}
	}
}
