using System.Net;
using System.Net.Http.Json;
using Kura.Models;

namespace Kura.Tests.Integration;

public sealed class FolderPickerTests : LibraryFolderTest, IDisposable
{
	private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

	private readonly SessionBus _bus = new();

	public void Dispose() => _bus.Dispose();

	[Fact]
	public async Task A_folder_chosen_comes_back_as_its_path_and_the_picker_starts_in_the_folder_given()
	{
		string from = Folder("Pictures");
		string chosen = Folder("Pictures/My #1 pics? 蔵");
		using var portal = await StandInPortal.StartAsync(_bus);
		portal.Answer = new PickerAnswer(0, $"{FolderPaths.FileUri(from)}/My%20%231%20pics%3F%20%E8%94%B5");

		var response = await KuraApp.Succeeded<ChosenFolderResponse>(await Choose(Start(sessionBus: _bus.Address), from));

		Assert.Equal(chosen, response.Path);
		Assert.Equal(new PickerOpened(true, $"{from}\0"), await portal.Opened);
	}

	[Fact]
	public async Task Cancelling_the_picker_chooses_nothing()
	{
		using var portal = await StandInPortal.StartAsync(_bus);
		portal.Answer = new PickerAnswer(1);

		var response = await KuraApp.Succeeded<ChosenFolderResponse>(await Choose(Start(sessionBus: _bus.Address)));

		Assert.Null(response.Path);
	}

	[Fact]
	public async Task Starting_from_a_folder_that_isnt_there_leaves_where_the_picker_starts_to_the_desktop()
	{
		using var portal = await StandInPortal.StartAsync(_bus);
		portal.Answer = new PickerAnswer(1);

		await Choose(Start(sessionBus: _bus.Address), Path.Combine(LibraryFolder, "nothing-here"));

		Assert.Null((await portal.Opened).StartsIn);
	}

	[Fact]
	public async Task Leaving_before_choosing_closes_the_picker()
	{
		using var portal = await StandInPortal.StartAsync(_bus);
		using var leaving = new CancellationTokenSource();
		var choosing = Start(sessionBus: _bus.Address).Client.PostAsJsonAsync("/api/folders/choose", new ChooseFolderRequest(null), leaving.Token);

		await portal.Opened.WaitAsync(Patience);
		await leaving.CancelAsync();

		await portal.Closed.WaitAsync(Patience);
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => choosing);
	}

	[Fact]
	public async Task Choosing_is_refused_saying_why_when_the_desktop_cant_give_a_folder()
	{
		await KuraApp.Refused(await Choose(Start(sessionBus: "")), HttpStatusCode.BadGateway);
		await KuraApp.Refused(await Choose(Start(sessionBus: $"unix:path={Path.Combine(LibraryFolder, "no-bus")}")), HttpStatusCode.BadGateway);
		await KuraApp.Refused(await Choose(Start(sessionBus: _bus.Address)), HttpStatusCode.BadGateway);

		using var portal = await StandInPortal.StartAsync(_bus);
		portal.Answer = new PickerAnswer(2);
		await KuraApp.Refused(await Choose(Start(sessionBus: _bus.Address)), HttpStatusCode.BadGateway);
	}

	[Fact]
	public async Task Kura_stopping_closes_the_picker()
	{
		using var portal = await StandInPortal.StartAsync(_bus);
		var kura = Start(sessionBus: _bus.Address);
		_ = Choose(kura);

		await portal.Opened.WaitAsync(Patience);
		kura.StopApplication();

		await portal.Closed.WaitAsync(Patience);
	}

	[Fact]
	public async Task Losing_the_session_bus_while_choosing_is_refused_regression_the_picker_waited_forever_when_the_bus_went_after_it_opened()
	{
		using var portal = await StandInPortal.StartAsync(_bus);
		var choosing = Choose(Start(sessionBus: _bus.Address));

		await portal.Opened.WaitAsync(Patience);
		_bus.Dispose();

		await KuraApp.Refused(await choosing.WaitAsync(Patience), HttpStatusCode.BadGateway);
	}

	[Fact]
	public async Task A_folder_that_isnt_on_this_machine_is_refused()
	{
		using var portal = await StandInPortal.StartAsync(_bus);
		portal.Answer = new PickerAnswer(0, "smb://nas/pictures");

		Assert.Contains("smb://nas/pictures", await KuraApp.Refused(await Choose(Start(sessionBus: _bus.Address)), HttpStatusCode.BadGateway));
	}

	private static Task<HttpResponseMessage> Choose(KuraApp kura, string? from = null) =>
		kura.Client.PostAsJsonAsync("/api/folders/choose", new ChooseFolderRequest(from));

	private string Folder(string relativePath) => Directory.CreateDirectory(Path.Combine(LibraryFolder, relativePath)).FullName;
}
