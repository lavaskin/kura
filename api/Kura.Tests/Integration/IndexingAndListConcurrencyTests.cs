using System.Net;
using System.Net.Http.Json;
using Kura.Desktop;
using Kura.Indexing;
using Kura.Libraries;
using Kura.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Kura.Tests.Integration;

public sealed class IndexingAndListConcurrencyTests : LibraryFolderTest
{
	[Fact]
	public async Task Deleting_an_image_while_the_indexer_adds_another_copy_keeps_undo_and_indexes_the_copy_cleanly()
	{
		string original = TestMedia.Image(LibraryFolder, "a.png", 1);
		byte[] bytes = await File.ReadAllBytesAsync(original);
		var kura = Start(services: services =>
		{
			services.AddSingleton<Trash, WaitingTrash>();
			services.AddSingleton<MediaReader, WaitingMediaReader>();
		});
		var library = await kura.AddLibrary(LibraryFolder);
		var image = (await kura.ImagesWhen(library.Id, images => images.Count == 1, "the original image")).Single();

		var reader = (WaitingMediaReader)kura.Service<MediaReader>();
		var trash = (WaitingTrash)kura.Service<Trash>();
		reader.HoldOn("copy.png");
		string copyPath = Path.Combine(LibraryFolder, "copy.png");
		await File.WriteAllBytesAsync(copyPath, bytes);
		File.SetLastWriteTimeUtc(copyPath, DateTime.UtcNow.AddSeconds(-5));

		var reading = await reader.Holding;
		Assert.Null(reading.Media);

		trash.HoldAfter(1);
		Task<HttpResponseMessage> deleteTask;
		try
		{
			deleteTask = kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/images/delete", new DeleteImagesRequest([image.Id]));
			await trash.Holding;
			reader.Release();
			await Task.Delay(TimeSpan.FromMilliseconds(250));
		}
		finally
		{
			reader.Release();
			trash.Release();
		}

		var deleted = await KuraApp.Succeeded<DeletedImagesResponse>(await deleteTask);
		Assert.Equal([image.Id], deleted.Ids);

		var reindexed = (await kura.ImagesWhen(library.Id, images => images.Count == 1 && images[0].FileName == "copy.png", "the copy indexed")).Single();
		Assert.Null((await kura.Library(library.Id)).IndexingError);
		Assert.True(reindexed.DeletedBefore);
		Assert.True(reindexed.Width > 0 && reindexed.Height > 0);
		Assert.Equal(HttpStatusCode.OK, (await kura.Client.GetAsync($"/api/libraries/{library.Id}/thumbnails/{reindexed.Sha256}")).StatusCode);

		await kura.DeleteImages(library.Id, [reindexed.Id]);
		var restored = await kura.RestoreImages(library.Id, [image.Id]);
		Assert.Null(restored.Warning);
		Assert.True(File.Exists(original));
	}

	[Fact]
	public async Task Listing_duplicates_and_similar_pairs_stays_consistent_during_concurrent_deletes_and_recounts_stay_current()
	{
		for (int i = 1; i <= 6; i++)
		{
			string original = TestMedia.Picture(LibraryFolder, $"dup-{i}.png", i, 320, 240);
			File.Copy(original, Path.Combine(LibraryFolder, $"dup-{i}-copy.png"));
			TestMedia.Picture(LibraryFolder, $"sim-{i}.png", i, 240, 180);
		}

		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await KuraApp.Eventually(
			() => kura.Library(library.Id),
			l => l.Indexing is null && l.ImageCount == 12 && l.DuplicateCount == 6 && l.SimilarCount >= 6,
			"duplicates and similar pairs indexed");

		var ids = (await kura.Images(library.Id)).Select(i => i.Id).ToList();
		var open = kura.Service<LibraryService>().Find(library.Id);
		using var stop = new CancellationTokenSource();

		var readers = Task.Run(async () =>
		{
			while (!stop.IsCancellationRequested)
			{
				var duplicatesResponse = await kura.Client.GetAsync($"/api/libraries/{library.Id}/duplicates");
				Assert.Equal(HttpStatusCode.OK, duplicatesResponse.StatusCode);
				var duplicates = (await duplicatesResponse.Content.ReadFromJsonAsync<List<DuplicateResponse>>(KuraApp.Json))!;
				Assert.All(duplicates, d =>
				{
					Assert.True(d.Files.Count >= 2);
					Assert.Contains(d.Files, f => f.Id == d.Suggested);
				});

				var similarResponse = await kura.Client.GetAsync($"/api/libraries/{library.Id}/similar");
				Assert.Equal(HttpStatusCode.OK, similarResponse.StatusCode);
				var similar = (await similarResponse.Content.ReadFromJsonAsync<List<SimilarResponse>>(KuraApp.Json))!;
				Assert.All(similar, s => Assert.Equal(2, s.Images.Count));
			}
		});

		var recounters = Enumerable.Range(0, 3).Select(_ => Task.Run(async () =>
		{
			while (!stop.IsCancellationRequested)
			{
				await using var db = open.OpenDb();
				await open.RefreshAsync(db, CancellationToken.None);
			}
		})).ToList();

		try
		{
			int expected = ids.Count;
			foreach (int id in ids)
			{
				await kura.DeleteImages(library.Id, [id]);
				expected--;
				Assert.True((await kura.Library(library.Id)).ImageCount <= expected);
			}
		}
		finally
		{
			await stop.CancelAsync();
		}

		await Task.WhenAll([readers, .. recounters]);
		var finalStatus = await kura.Library(library.Id);
		Assert.Equal((0, 0, 0), (finalStatus.ImageCount, finalStatus.DuplicateCount, finalStatus.SimilarCount));
	}
}
