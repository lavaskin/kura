using System.Net;
using System.Net.Http.Json;
using Kura.Data;
using Kura.Indexing;
using Kura.Libraries;
using Kura.Models;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Kura.Tests.Integration;

public sealed class ImportAndTidyConcurrencyTests : LibraryFolderTest
{
	private static readonly TimeSpan GetAhead = TimeSpan.FromSeconds(2);

	[Fact]
	public async Task Tidy_undo_and_keep_sorted_are_refused_while_an_import_is_queued_before_its_first_batch_finishes()
	{
		TestMedia.Image(LibraryFolder, "genshin/hutao/_lewd/a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		await kura.Import(library.Id, new ImportRequest(null, null, null, null, false));
		Assert.Equal(HttpStatusCode.Accepted, (await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy", null)).StatusCode);
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Tidying is null && l.KeepSorted && l.TidiedAt is not null, "the library tidied");

		var open = kura.Service<LibraryService>().Find(library.Id);
		using (BeginImmediateLock(open.DatabasePath))
		{
			open.Import(new Folders.ImportPlan([]));

			var status = await kura.Library(library.Id);
			Assert.NotNull(status.Importing);
			Assert.Equal(0, status.Importing.Done);

			Assert.Contains(
				"importing",
				await KuraApp.Refused(await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy", null), HttpStatusCode.Conflict));
			Assert.Contains(
				"importing",
				await KuraApp.Refused(await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy/undo", null), HttpStatusCode.Conflict));
			Assert.Contains(
				"importing",
				await KuraApp.Refused(
					await kura.Client.PatchAsJsonAsync($"/api/libraries/{library.Id}", new ChangeLibraryRequest(null, true), KuraApp.Json),
					HttpStatusCode.Conflict));
		}

		await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Importing is null, "the queued import to finish");
	}

	[Fact]
	public async Task Restore_and_import_overlap_refuses_conflicting_start_and_never_drops_an_accepted_import()
	{
		TestMedia.Image(LibraryFolder, "genshin/hutao/a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		string snapshot = (await kura.Client.GetFromJsonAsync<SnapshotListResponse>($"/api/libraries/{library.Id}/snapshots", KuraApp.Json))!
			.Snapshots.First().FileName;
		var open = kura.Service<LibraryService>().Find(library.Id);

		Task<HttpResponseMessage> importTask;
		using (BeginImmediateLock(open.DatabasePath))
		{
			importTask = kura.PostImport(library.Id, new ImportRequest(null, null, null, null, false));
			await KuraApp.Eventually(() => Task.FromResult(open.Importing), importing => importing, "the import to enter review");

			Assert.Contains(
				"importing",
				await KuraApp.Refused(
					await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/snapshots/restore", new RestoreSnapshotRequest(snapshot), KuraApp.Json),
					HttpStatusCode.Conflict));
		}

		Assert.Equal(HttpStatusCode.Accepted, (await importTask).StatusCode);
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Importing is null && l.ImportedAt is not null, "the accepted import to finish");
		Assert.Contains("hutao", (await kura.Tags(library.Id)).Tags.Select(t => t.Name));

		Task<HttpResponseMessage> restoreTask;
		await using (open.OpenDb())
		{
			restoreTask = kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/snapshots/restore", new RestoreSnapshotRequest(snapshot), KuraApp.Json);
			await KuraApp.Eventually(() => Task.FromResult(open.Status.State), state => state == LibraryState.Opening, "restore to start");
			Assert.Contains(
				"restoring",
				await KuraApp.Refused(
					await kura.PostImport(library.Id, new ImportRequest(null, null, null, null, false)),
					HttpStatusCode.Conflict));
		}

		await KuraApp.Succeeded<RestoredSnapshotResponse>(await restoreTask);
	}

	[Fact]
	public async Task Enabling_keep_sorted_and_starting_an_import_concurrently_never_leaves_keep_sorted_on_during_the_import()
	{
		TestMedia.Image(LibraryFolder, "genshin/hutao/_lewd/a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		await kura.Import(library.Id, new ImportRequest(null, null, null, null, false));
		Assert.Equal(HttpStatusCode.Accepted, (await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy", null)).StatusCode);
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Tidying is null && l.KeepSorted, "tidy to finish");
		await KuraApp.Succeeded<LibraryResponse>(
			await kura.Client.PatchAsJsonAsync($"/api/libraries/{library.Id}", new ChangeLibraryRequest(true, false), KuraApp.Json));

		var open = kura.Service<LibraryService>().Find(library.Id);
		Task<HttpResponseMessage> patchTask;
		Task<HttpResponseMessage> importTask;
		using (BeginImmediateLock(open.DatabasePath))
		{
			patchTask = kura.Client.PatchAsJsonAsync($"/api/libraries/{library.Id}", new ChangeLibraryRequest(false, true), KuraApp.Json);
			await Task.Delay(TimeSpan.FromMilliseconds(100));
			importTask = kura.PostImport(library.Id, new ImportRequest(null, null, null, null, false));
			await Task.Delay(TimeSpan.FromMilliseconds(100));
		}

		var patchResponse = await patchTask;
		Assert.Equal(HttpStatusCode.Accepted, (await importTask).StatusCode);
		Assert.True(patchResponse.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict);
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Importing is null, "the import to finish");

		var after = await kura.Library(library.Id);
		Assert.False(after.KeepSorted);
		Assert.Equal(patchResponse.StatusCode == HttpStatusCode.Conflict, after.Ratings);
	}

	[Fact]
	public async Task Deleting_a_folder_level_or_fallback_category_is_refused_while_a_tidy_runs()
	{
		TestMedia.Image(LibraryFolder, "genshin/hutao/_lewd/a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		var ids = await kura.CategoryIds(library.Id);
		await KuraApp.Succeeded<List<CategoryResponse>>(await kura.Client.PutAsJsonAsync(
			$"/api/libraries/{library.Id}/folder-levels",
			new FolderLevelsRequest([ids["series"], ids["character"]], true, ids["artist"]),
			KuraApp.Json));
		await kura.Import(library.Id, new ImportRequest(null, null, null, null, false));

		var open = kura.Service<LibraryService>().Find(library.Id);
		using (BeginImmediateLock(open.DatabasePath))
		{
			Assert.Equal(HttpStatusCode.Accepted, (await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy", null)).StatusCode);
			await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Tidying is not null, "tidy to start");

			Assert.Contains(
				"tidying",
				await KuraApp.Refused(await kura.Client.DeleteAsync($"/api/libraries/{library.Id}/categories/{ids["series"]}"), HttpStatusCode.Conflict));
			Assert.Contains(
				"tidying",
				await KuraApp.Refused(await kura.Client.DeleteAsync($"/api/libraries/{library.Id}/categories/{ids["artist"]}"), HttpStatusCode.Conflict));
		}

		await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Tidying is null, "tidy to finish");
		var remaining = await kura.CategoryIds(library.Id);
		Assert.Contains("series", remaining.Keys);
		Assert.Contains("artist", remaining.Keys);
	}

	[Fact]
	public async Task Changing_library_settings_validates_every_field_before_saving_any_change()
	{
		TestMedia.Image(LibraryFolder, "genshin/hutao/_lewd/a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);

		await KuraApp.Refused(
			await kura.Client.PatchAsJsonAsync($"/api/libraries/{library.Id}", new ChangeLibraryRequest(false, true), KuraApp.Json),
			HttpStatusCode.Conflict);
		Assert.True((await kura.Library(library.Id)).Ratings);

		await kura.Import(library.Id, new ImportRequest(null, null, null, null, false));
		Assert.Equal(HttpStatusCode.Accepted, (await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy", null)).StatusCode);
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Tidying is null && l.KeepSorted, "tidy to finish");
		await KuraApp.Succeeded<LibraryResponse>(
			await kura.Client.PatchAsJsonAsync($"/api/libraries/{library.Id}", new ChangeLibraryRequest(true, false), KuraApp.Json));

		await KuraApp.Refused(
			await kura.Client.PatchAsJsonAsync($"/api/libraries/{library.Id}", new ChangeLibraryRequest(false, true, SimilarAlike: 50), KuraApp.Json),
			HttpStatusCode.BadRequest);
		var afterAlike = await kura.Library(library.Id);
		Assert.True(afterAlike.Ratings);
		Assert.False(afterAlike.KeepSorted);
		Assert.Equal(PerceptualHashes.DefaultAlike, afterAlike.SimilarAlike);

		await KuraApp.Refused(
			await kura.Client.PatchAsJsonAsync(
				$"/api/libraries/{library.Id}",
				new ChangeLibraryRequest(false, true, LookUpFrom: (LookUpFrom)999),
				KuraApp.Json),
			HttpStatusCode.BadRequest);
		var afterLookUp = await kura.Library(library.Id);
		Assert.True(afterLookUp.Ratings);
		Assert.False(afterLookUp.KeepSorted);
		Assert.Equal(LookUpFrom.Inbox, afterLookUp.LookUpFrom);
	}

	[Fact]
	public async Task A_library_busy_changing_its_categories_doesnt_hold_up_an_import_into_another_or_removing_it_regression_every_library_waited_for_it()
	{
		using var otherFolder = new TempFolder();
		TestMedia.Image(LibraryFolder, "genshin/hutao/a.png", 1);
		TestMedia.Image(otherFolder.Path, "genshin/raiden/b.png", 2);
		var kura = Start();
		var busy = await kura.AddLibrary(LibraryFolder);
		var other = await kura.AddLibrary(otherFolder.Path);
		await kura.Indexed(busy.Id, 1);
		await kura.Indexed(other.Id, 1);

		var release = new TaskCompletionSource();
		var changing = await HoldTurnAsync(kura.Service<LibraryService>().Find(busy.Id), release.Task);
		var waiting = kura.PostImport(busy.Id, new ImportRequest(null, null, null, null, false));
		await Task.Delay(GetAhead);

		await kura.Import(other.Id, new ImportRequest(null, null, null, null, false)).WaitAsync(TimeSpan.FromSeconds(15));
		Assert.True((await kura.Client.DeleteAsync($"/api/libraries/{other.Id}").WaitAsync(TimeSpan.FromSeconds(15))).IsSuccessStatusCode);
		Assert.False(waiting.IsCompleted);

		release.SetResult();
		await changing;
		Assert.Equal(HttpStatusCode.Accepted, (await waiting).StatusCode);
	}

	[Fact]
	public async Task Operations_waiting_their_turn_when_their_library_is_removed_are_refused_as_one_kura_cant_find()
	{
		TestMedia.Image(LibraryFolder, "genshin/hutao/_lewd/a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		var ids = await kura.CategoryIds(library.Id);
		await kura.Import(library.Id, new ImportRequest(null, null, null, null, false));
		Assert.Equal(HttpStatusCode.Accepted, (await kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy", null)).StatusCode);
		await KuraApp.Eventually(() => kura.Library(library.Id), l => l.Tidying is null && l.KeepSorted, "tidy to finish");

		var release = new TaskCompletionSource();
		var changing = await HoldTurnAsync(kura.Service<LibraryService>().Find(library.Id), release.Task);
		List<Task<HttpResponseMessage>> waiting =
		[
			kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy", null),
			kura.Client.PostAsync($"/api/libraries/{library.Id}/tidy/undo", null),
			kura.PostImport(library.Id, new ImportRequest(null, null, null, null, false)),
			kura.Client.DeleteAsync($"/api/libraries/{library.Id}/categories/{ids["artist"]}"),
		];
		await Task.Delay(GetAhead);
		Assert.True((await kura.Client.DeleteAsync($"/api/libraries/{library.Id}")).IsSuccessStatusCode);
		Assert.All(waiting, request => Assert.False(request.IsCompleted));

		release.SetResult();
		await changing;
		foreach (var request in waiting)
		{
			Assert.Equal("Couldn't find that library.", await KuraApp.Refused(await request, HttpStatusCode.NotFound));
		}

		Assert.Contains("artist", (await kura.CategoryIds((await kura.AddLibrary(LibraryFolder)).Id)).Keys);
	}

	[Fact]
	public async Task A_category_change_waiting_its_turn_when_a_restore_starts_is_refused_regression_it_was_saved_to_the_database_being_replaced()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		var ids = await kura.CategoryIds(library.Id);
		var open = kura.Service<LibraryService>().Find(library.Id);

		var release = new TaskCompletionSource();
		var changing = await HoldTurnAsync(open, release.Task);
		var restoring = open.Gate.BeginRestoreAsync("Couldn't restore the snapshot", CancellationToken.None);
		var deleting = kura.Client.DeleteAsync($"/api/libraries/{library.Id}/categories/{ids["artist"]}");
		await Task.Delay(GetAhead);
		release.SetResult();
		await changing;
		using (await restoring)
		{
			Assert.Contains("restoring", await KuraApp.Refused(await deleting, HttpStatusCode.Conflict));
		}

		Assert.Contains("artist", (await kura.CategoryIds(library.Id)).Keys);
	}

	[Fact]
	public async Task Removing_a_library_still_indexing_holds_up_only_adding_its_folder_again_regression_every_library_waited_for_it_to_close()
	{
		using var otherFolder = new TempFolder();
		TestMedia.Image(LibraryFolder, "a.png", 1);
		TestMedia.Image(otherFolder.Path, "b.png", 2);
		var kura = Start(services: services => services.AddSingleton<MediaReader, WaitingMediaReader>());
		var reader = (WaitingMediaReader)kura.Service<MediaReader>();
		reader.HoldOn("a.png");
		Task<HttpResponseMessage> removing;
		Task<HttpResponseMessage> addingAgain;
		try
		{
			var busy = await kura.AddLibrary(LibraryFolder);
			await reader.Holding;
			removing = kura.Client.DeleteAsync($"/api/libraries/{busy.Id}");
			await KuraApp.Eventually(
				async () => (await kura.Client.GetAsync($"/api/libraries/{busy.Id}")).StatusCode,
				status => status == HttpStatusCode.NotFound,
				"the library to leave the list");
			addingAgain = kura.Add(LibraryFolder);
			await Task.Delay(GetAhead);

			var other = await kura.AddLibrary(otherFolder.Path).WaitAsync(TimeSpan.FromSeconds(15));
			await kura.Indexed(other.Id, 1);
			Assert.True((await kura.Client.DeleteAsync($"/api/libraries/{other.Id}").WaitAsync(TimeSpan.FromSeconds(15))).IsSuccessStatusCode);
			Assert.False(removing.IsCompleted);
			Assert.False(addingAgain.IsCompleted);
		}
		finally
		{
			reader.Release();
		}

		Assert.True((await removing).IsSuccessStatusCode);
		await kura.Indexed((await KuraApp.Succeeded<LibraryResponse>(await addingAgain)).Id, 1);
	}

	private static async Task<Task> HoldTurnAsync(Library library, Task release)
	{
		var holding = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var changing = library.Gate.ChangeCategoriesAsync(
			library,
			"Couldn't hold the library",
			() => Task.FromResult(false),
			async () =>
			{
				holding.SetResult();
				await release;
				return true;
			},
			CancellationToken.None);
		await holding.Task;
		return changing;
	}

	private static IDisposable BeginImmediateLock(string databasePath)
	{
		var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = databasePath, Pooling = false }.ToString());
		connection.Open();
		using var begin = connection.CreateCommand();
		begin.CommandText = "BEGIN IMMEDIATE";
		begin.ExecuteNonQuery();
		return new WriteLock(connection);
	}

	private sealed class WriteLock(SqliteConnection connection) : IDisposable
	{
		public void Dispose()
		{
			using var rollback = connection.CreateCommand();
			rollback.CommandText = "ROLLBACK";
			rollback.ExecuteNonQuery();
			connection.Dispose();
		}
	}
}
