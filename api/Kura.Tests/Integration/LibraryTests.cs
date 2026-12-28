using System.Net;
using System.Net.Http.Json;
using System.Runtime.Versioning;
using Kura.Models;

namespace Kura.Tests.Integration;

public sealed class LibraryTests : LibraryFolderTest
{
	private readonly KuraApp _kura;

	public LibraryTests() => _kura = Start();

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
		Assert.Contains(folder, await File.ReadAllTextAsync(Path.Combine(ConfigFolder, "libraries.json")));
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
		File.WriteAllText(Path.Combine(LibraryFolder, "a-file.png"), "");

		await KuraApp.Refused(await _kura.Add(path.Replace("{root}", LibraryFolder)), status);
	}

	[Fact]
	public async Task Adding_refuses_a_link_to_a_library_or_to_a_folder_inside_one()
	{
		string library = Folder("library");
		Folder("library/inside");
		await _kura.AddLibrary(library);
		Directory.CreateSymbolicLink(Path.Combine(LibraryFolder, "link"), library);
		Directory.CreateSymbolicLink(Path.Combine(LibraryFolder, "link-inside"), Path.Combine(library, "inside"));

		await KuraApp.Refused(await _kura.Add(Path.Combine(LibraryFolder, "link")), HttpStatusCode.Conflict);
		await KuraApp.Refused(await _kura.Add(Path.Combine(LibraryFolder, "link-inside")), HttpStatusCode.Conflict);
	}

	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task Adding_refuses_a_folder_kura_cant_write_its_kura_folder_in()
	{
		string folder = Folder("read-only");
		File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
		try
		{
			await KuraApp.Refused(await _kura.Add(folder), HttpStatusCode.BadRequest);
			Assert.False(Directory.Exists(Path.Combine(folder, ".kura")));
		}
		finally
		{
			File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		}
	}

	[Fact]
	public async Task An_unknown_library_is_a_404_with_an_error_body() =>
		await KuraApp.Refused(await _kura.Client.GetAsync("/api/libraries/nothing/images"), HttpStatusCode.NotFound);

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
	public async Task Adding_a_library_saves_its_initial_ratings_and_suggestions_settings_without_overwriting_an_existing_database()
	{
		string offFolder = Folder("photos");
		var off = await _kura.AddLibrary(offFolder, ratings: false, suggestions: false);
		Assert.False(off.Ratings);
		Assert.False(off.Suggestions);

		string ratingsOffFolder = Folder("art");
		var ratingsOff = await _kura.AddLibrary(ratingsOffFolder, ratings: false);
		Assert.False(ratingsOff.Ratings);
		Assert.True(ratingsOff.Suggestions);

		string defaultsFolder = Folder("anime");
		var defaults = await _kura.AddLibrary(defaultsFolder);
		Assert.True(defaults.Ratings);
		Assert.True(defaults.Suggestions);

		Assert.Equal(HttpStatusCode.NoContent, (await _kura.Client.DeleteAsync($"/api/libraries/{off.Id}")).StatusCode);
		Assert.Equal(HttpStatusCode.NoContent, (await _kura.Client.DeleteAsync($"/api/libraries/{defaults.Id}")).StatusCode);

		var readdedOff = await _kura.AddLibrary(offFolder, ratings: true, suggestions: true);
		Assert.False(readdedOff.Ratings);
		Assert.False(readdedOff.Suggestions);

		var readdedDefaults = await _kura.AddLibrary(defaultsFolder, ratings: false, suggestions: false);
		Assert.True(readdedDefaults.Ratings);
		Assert.True(readdedDefaults.Suggestions);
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

	private string Folder(string relativePath) => Directory.CreateDirectory(Path.Combine(LibraryFolder, relativePath)).FullName;
}
