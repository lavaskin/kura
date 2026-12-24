using System.Net;
using Kura.Models;

namespace Kura.Tests.Integration;

public sealed class CrossSiteTests : LibraryFolderTest
{
	private const string OwnOrigin = "http://localhost";

	[Fact]
	public async Task A_change_sent_from_another_sites_page_is_refused_and_moves_nothing_regression_any_page_could_tidy_a_library()
	{
		TestMedia.Image(LibraryFolder, "genshin/hutao/_lewd/hutao.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		await kura.Import(library.Id, new ImportRequest(null, null, null, null, false));

		(string? Site, string? Origin)[] fromOtherSites =
		[
			("cross-site", "https://attacker.example"),
			("same-site", "http://localhost:4202"),
			(null, "https://attacker.example"),
			(null, "null"),
		];
		foreach (var (site, origin) in fromOtherSites)
		{
			await KuraApp.Refused(await kura.Client.SendAsync(Tidy(library.Id, site, origin)), HttpStatusCode.Forbidden);
		}

		var untouched = await kura.Library(library.Id);
		Assert.Equal((false, null), (untouched.KeepSorted, untouched.TidiedAt));
		Assert.True(File.Exists(Path.Combine(LibraryFolder, "genshin/hutao/_lewd/hutao.png")));

		var own = await kura.Client.SendAsync(Tidy(library.Id, "same-origin", OwnOrigin));
		Assert.True(own.StatusCode == HttpStatusCode.Accepted, await own.Content.ReadAsStringAsync());
		await KuraApp.Eventually(
			() => Task.FromResult(File.Exists(Path.Combine(LibraryFolder, "genshin/hutao/hutao.png"))),
			moved => moved,
			"the file moved by the Tidy from kura's own page");
	}

	[Theory]
	[InlineData("same-origin", OwnOrigin)]
	[InlineData("none", null)]
	[InlineData(null, OwnOrigin)]
	[InlineData(null, null)]
	public async Task A_change_from_kuras_own_page_an_address_typed_or_a_script_reaches_the_controller(string? site, string? origin)
	{
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 0);

		Assert.Contains("haven't been imported", await KuraApp.Refused(await kura.Client.SendAsync(Tidy(library.Id, site, origin)), HttpStatusCode.Conflict));
	}

	[Fact]
	public async Task Another_sites_page_can_still_send_a_get()
	{
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		var request = new HttpRequestMessage(HttpMethod.Get, $"/api/libraries/{library.Id}");
		request.Headers.Add("Sec-Fetch-Site", "cross-site");
		request.Headers.Add("Origin", "https://attacker.example");

		var response = await kura.Client.SendAsync(request);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	private static HttpRequestMessage Tidy(string libraryId, string? site, string? origin)
	{
		var request = new HttpRequestMessage(HttpMethod.Post, $"/api/libraries/{libraryId}/tidy");
		if (site is not null)
		{
			request.Headers.Add("Sec-Fetch-Site", site);
		}

		if (origin is not null)
		{
			request.Headers.Add("Origin", origin);
		}

		return request;
	}
}
