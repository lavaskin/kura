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
}
