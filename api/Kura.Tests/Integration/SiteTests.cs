using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Kura.Models;

namespace Kura.Tests.Integration;

public sealed class SiteTests(KuraFactory factory) : IClassFixture<KuraFactory>
{
	private readonly HttpClient _client = factory.CreateClient();

	[Fact]
	public async Task Status_reports_the_version_in_package_json_the_one_place_a_release_bumps()
	{
		var status = await _client.GetFromJsonAsync<StatusResponse>("/api/status");

		Assert.Equal(PackageJsonVersion(), status?.Version);
	}

	[Theory]
	[InlineData("/")]
	[InlineData("/libraries/some-library/images")]
	public async Task A_page_address_gets_the_site_so_a_link_or_reload_opens_that_page(string path)
	{
		var response = await _client.GetAsync(path);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Contains(KuraFactory.IndexMarker, await response.Content.ReadAsStringAsync());
		Assert.True(response.Headers.CacheControl?.NoCache);
	}

	[Fact]
	public async Task Index_html_asked_for_by_name_is_never_cached_either_so_a_tab_picks_up_a_new_release()
	{
		var response = await _client.GetAsync("/index.html");

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.True(response.Headers.CacheControl?.NoCache);
	}

	[Theory]
	[InlineData("/api/nothing-here")]
	[InlineData("/api/status/extra")]
	public async Task An_unknown_api_address_is_a_404_with_an_error_body_not_the_site(string path)
	{
		var response = await _client.GetAsync(path);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		var body = await response.Content.ReadFromJsonAsync<ErrorResponse>();
		Assert.False(string.IsNullOrWhiteSpace(body?.Error));
	}

	private static string PackageJsonVersion()
	{
		var folder = new DirectoryInfo(AppContext.BaseDirectory);
		while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "package.json")))
		{
			folder = folder.Parent;
		}

		Assert.NotNull(folder);
		using var package = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder.FullName, "package.json")));
		return package.RootElement.GetProperty("version").GetString()!;
	}
}
