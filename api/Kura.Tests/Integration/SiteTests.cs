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
	public async Task A_missing_file_is_a_404_not_the_site_so_an_old_tab_asking_for_a_replaced_script_doesnt_get_html()
	{
		var response = await _client.GetAsync("/main-ABCDEF12.js");

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Fact]
	public async Task Index_html_asked_for_by_name_is_never_cached_either_so_a_tab_picks_up_a_new_release()
	{
		var response = await _client.GetAsync("/index.html");

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.True(response.Headers.CacheControl?.NoCache);
	}

	[Theory]
	[InlineData("/favicon.svg")]
	[InlineData("/manifest.webmanifest")]
	public async Task A_file_whose_name_stays_the_same_between_releases_is_never_cached_regression_a_new_releases_icon_kept_the_last_ones(string path)
	{
		var response = await _client.GetAsync(path);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.True(response.Headers.CacheControl?.NoCache);
	}

	[Theory]
	[InlineData("/chunk-Cm625MJ-.js")]
	[InlineData("/styles-XHTEVSOY.css")]
	public async Task A_built_file_named_for_its_contents_can_be_kept_since_a_new_release_names_it_differently(string path)
	{
		var response = await _client.GetAsync(path);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Null(response.Headers.CacheControl);
	}

	[Theory]
	[InlineData("GET", "/api")]
	[InlineData("GET", "/api/nothing-here")]
	[InlineData("GET", "/api/status/extra")]
	[InlineData("POST", "/api/nothing-here")]
	public async Task An_unknown_api_address_is_a_404_with_an_error_body_not_the_site(string method, string path)
	{
		var response = await _client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		var body = await response.Content.ReadFromJsonAsync<ErrorResponse>();
		Assert.False(string.IsNullOrWhiteSpace(body?.Error));
	}

	[Fact]
	public async Task A_request_for_another_host_is_refused_so_a_web_page_cant_reach_kura_by_dns_rebinding()
	{
		var request = new HttpRequestMessage(HttpMethod.Get, "/api/status");
		request.Headers.Host = "kura.attacker.example";

		var response = await _client.SendAsync(request);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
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
