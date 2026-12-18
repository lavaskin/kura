using System.Net;
using System.Net.Http.Json;
using Kura.Models;

namespace Kura.Tests.Integration;

public sealed class FolderPickerTests : IAsyncLifetime
{
	private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

	private readonly SessionBus _bus = new();
	private readonly TempFolder _folders = new();
	private readonly List<KuraApp> _apps = [];

	public Task InitializeAsync() => Task.CompletedTask;

	public async Task DisposeAsync()
	{
		foreach (var app in _apps)
		{
			await app.DisposeAsync();
		}

		_bus.Dispose();
		_folders.Dispose();
	}

	[Fact]
	public async Task A_folder_chosen_comes_back_as_its_path_and_the_picker_starts_in_the_folder_given()
	{
		string from = Folder("Pictures");
		string chosen = Folder("Pictures/My #1 pics? 蔵");
		using var portal = await StandInPortal.StartAsync(_bus);
		portal.Answer = new PickerAnswer(0, FileUri(chosen));

		var response = await Choose(Start(_bus.Address), from);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(chosen, (await response.Content.ReadFromJsonAsync<ChosenFolderResponse>(KuraApp.Json))!.Path);
		Assert.Equal(new PickerOpened("Add a library", true, $"{from}\0"), await portal.Opened);
	}

	[Fact]
	public async Task Cancelling_the_picker_chooses_nothing()
	{
		using var portal = await StandInPortal.StartAsync(_bus);
		portal.Answer = new PickerAnswer(1);

		var response = await Choose(Start(_bus.Address), Path.Combine(_folders.Path, "nothing-here"));

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Null((await response.Content.ReadFromJsonAsync<ChosenFolderResponse>(KuraApp.Json))!.Path);
		Assert.Null((await portal.Opened).StartsIn);
	}

	[Fact]
	public async Task Leaving_before_choosing_closes_the_picker()
	{
		using var portal = await StandInPortal.StartAsync(_bus);
		using var leaving = new CancellationTokenSource();
		var choosing = Start(_bus.Address).Client.PostAsJsonAsync("/api/folders/choose", new ChooseFolderRequest(null), leaving.Token);

		await portal.Opened.WaitAsync(Patience);
		await leaving.CancelAsync();

		await portal.Closed.WaitAsync(Patience);
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => choosing);
	}

	[Fact]
	public async Task Choosing_is_refused_saying_why_when_the_desktop_cant_give_a_folder()
	{
		await AssertRefused(Start(""), "isn't running in a desktop session");
		await AssertRefused(Start($"unix:path={Path.Combine(_folders.Path, "no-bus")}"), "couldn't reach the desktop's session bus");
		await AssertRefused(Start(_bus.Address), "no desktop portal answered");

		using var portal = await StandInPortal.StartAsync(_bus);
		portal.Answer = new PickerAnswer(2);
		await AssertRefused(Start(_bus.Address), "the desktop closed the folder picker");
	}

	[Fact]
	public async Task A_folder_that_isnt_on_this_machine_is_refused()
	{
		using var portal = await StandInPortal.StartAsync(_bus);
		portal.Answer = new PickerAnswer(0, "smb://nas/pictures");

		await AssertRefused(Start(_bus.Address), "kura can only add a folder on this machine, not smb://nas/pictures");
	}

	private KuraApp Start(string sessionBus)
	{
		var app = new KuraApp(sessionBus: sessionBus);
		_apps.Add(app);
		return app;
	}

	private static Task<HttpResponseMessage> Choose(KuraApp kura, string? from = null) =>
		kura.Client.PostAsJsonAsync("/api/folders/choose", new ChooseFolderRequest(from));

	private static async Task AssertRefused(KuraApp kura, string reason)
	{
		var response = await Choose(kura);

		Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
		Assert.Contains(reason, (await response.Content.ReadFromJsonAsync<ErrorResponse>())!.Error);
	}

	private string Folder(string relativePath) => Directory.CreateDirectory(Path.Combine(_folders.Path, relativePath)).FullName;

	private static string FileUri(string path) => "file://" + string.Join('/', path.Split('/').Select(Uri.EscapeDataString));
}
