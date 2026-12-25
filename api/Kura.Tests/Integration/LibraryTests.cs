using System.Net;
using System.Net.Http.Json;
using System.Runtime.Versioning;
using Kura.Models;

namespace Kura.Tests.Integration;

public sealed class LibraryTests : IAsyncLifetime
{
	private readonly TempFolder _folders = new();
	private readonly TempFolder _config = new();
	private readonly KuraApp _kura;

	public LibraryTests()
	{
		_kura = new KuraApp(_config.Path);
	}

	[Fact]
	public async Task Adding_a_folder_makes_its_kura_folder_and_lists_it_under_its_name()
	{
		string folder = Folder("My Pictures");
		TestMedia.Image(folder, "a.png", 1);

		var added = await _kura.AddLibrary($"{folder}/");

		Assert.Equal(("my-pictures", "My Pictures", folder), (added.Id, added.Name, added.Path));
		Assert.True(File.Exists(Path.Combine(folder, ".kura", "library.db")));
		var listed = await _kura.Client.GetFromJsonAsync<List<LibraryResponse>>("/api/libraries", KuraApp.Json);
		Assert.Equal(["my-pictures"], listed!.Select(l => l.Id));
		Assert.Contains(folder, await File.ReadAllTextAsync(Path.Combine(_config.Path, "libraries.json")));
	}

	[Fact]
	public async Task Adding_a_folder_whose_name_ends_in_a_space_succeeds_regression_trimming_dropped_the_trailing_space()
	{
		string folder = Folder("My Pictures ");
		TestMedia.Image(folder, "a.png", 1);

		var added = await _kura.AddLibrary(folder);

		Assert.Equal(("my-pictures", "My Pictures ", folder), (added.Id, added.Name, added.Path));
		await _kura.Indexed(added.Id, 1);
	}

	[Fact]
	public async Task Two_folders_with_the_same_name_get_their_own_ids()
	{
		var first = await _kura.AddLibrary(Folder("one/anime"));
		var second = await _kura.AddLibrary(Folder("two/anime"));

		Assert.Equal(("anime", "anime-2"), (first.Id, second.Id));
	}

	[Theory]
	[InlineData("", HttpStatusCode.BadRequest)]
	[InlineData("relative/folder", HttpStatusCode.BadRequest)]
	[InlineData("{root}/nothing-here", HttpStatusCode.BadRequest)]
	[InlineData("{root}/a-file.png", HttpStatusCode.BadRequest)]
	[InlineData("{root}/library", HttpStatusCode.Conflict)]
	[InlineData("{root}/library/inside", HttpStatusCode.Conflict)]
	[InlineData("{root}", HttpStatusCode.Conflict)]
	public async Task Adding_refuses_a_folder_that_isnt_one_or_is_already_part_of_a_library(string path, HttpStatusCode status)
	{
		await _kura.AddLibrary(Folder("library"));
		Folder("library/inside");
		File.WriteAllText(Path.Combine(_folders.Path, "a-file.png"), "");

		var response = await _kura.Add(path.Replace("{root}", _folders.Path));

		Assert.Equal(status, response.StatusCode);
		Assert.False(string.IsNullOrWhiteSpace((await response.Content.ReadFromJsonAsync<ErrorResponse>())?.Error));
	}

	[Fact]
	public async Task Adding_refuses_a_link_to_a_library_or_to_a_folder_inside_one()
	{
		string library = Folder("library");
		Folder("library/inside");
		await _kura.AddLibrary(library);
		Directory.CreateSymbolicLink(Path.Combine(_folders.Path, "link"), library);
		Directory.CreateSymbolicLink(Path.Combine(_folders.Path, "link-inside"), Path.Combine(library, "inside"));

		Assert.Equal(HttpStatusCode.Conflict, (await _kura.Add(Path.Combine(_folders.Path, "link"))).StatusCode);
		Assert.Equal(HttpStatusCode.Conflict, (await _kura.Add(Path.Combine(_folders.Path, "link-inside"))).StatusCode);
	}

	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task Adding_refuses_a_folder_kura_cant_write_its_kura_folder_in()
	{
		string folder = Folder("read-only");
		File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
		try
		{
			var response = await _kura.Add(folder);

			Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
			Assert.False(Directory.Exists(Path.Combine(folder, ".kura")));
		}
		finally
		{
			File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		}
	}

	[Fact]
	public async Task An_unknown_library_is_a_404_with_an_error_body()
	{
		var response = await _kura.Client.GetAsync("/api/libraries/nothing/images");

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.False(string.IsNullOrWhiteSpace((await response.Content.ReadFromJsonAsync<ErrorResponse>())?.Error));
	}

	[Fact]
	public async Task Removing_a_library_takes_it_off_the_list_and_keeps_its_kura_folder()
	{
		string folder = Folder("kept");
		var added = await _kura.AddLibrary(folder);

		var response = await _kura.Client.DeleteAsync($"/api/libraries/{added.Id}");

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.Empty((await _kura.Client.GetFromJsonAsync<List<LibraryResponse>>("/api/libraries", KuraApp.Json))!);
		Assert.True(File.Exists(Path.Combine(folder, ".kura", "library.db")));
	}

	[Fact]
	public async Task A_list_of_libraries_that_cant_be_read_is_set_aside_and_kura_starts_with_none_rather_than_not_starting()
	{
		using var config = new TempFolder();
		File.WriteAllText(Path.Combine(config.Path, "libraries.json"), "{ not json");
		await using var kura = new KuraApp(config.Path);

		var listed = await kura.Client.GetFromJsonAsync<List<LibraryResponse>>("/api/libraries", KuraApp.Json);

		Assert.Empty(listed!);
		Assert.Single(Directory.GetFiles(config.Path, "libraries.json.unreadable-*"));
	}

	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task A_list_of_libraries_kura_isnt_allowed_to_read_is_set_aside_too()
	{
		using var config = new TempFolder();
		string list = Path.Combine(config.Path, "libraries.json");
		File.WriteAllText(list, """{ "libraries": [] }""");
		File.SetUnixFileMode(list, UnixFileMode.None);
		await using var kura = new KuraApp(config.Path);

		var listed = await kura.Client.GetFromJsonAsync<List<LibraryResponse>>("/api/libraries", KuraApp.Json);

		Assert.Empty(listed!);
		Assert.False(File.Exists(list));
	}

	public Task InitializeAsync() => Task.CompletedTask;

	public async Task DisposeAsync()
	{
		await _kura.DisposeAsync();
		_folders.Dispose();
		_config.Dispose();
	}

	private string Folder(string relativePath) => Directory.CreateDirectory(Path.Combine(_folders.Path, relativePath)).FullName;
}
