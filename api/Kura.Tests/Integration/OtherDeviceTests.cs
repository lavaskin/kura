using System.Net;
using System.Net.Http.Json;
using Kura.Devices;
using Kura.Models;

namespace Kura.Tests.Integration;

public sealed class OtherDeviceTests : LibraryFolderTest
{
	private const string Password = "correct horse";

	[Fact]
	public async Task Another_device_signs_in_with_the_password_before_it_sees_a_librarys_images_while_this_pc_never_does()
	{
		TestMedia.Image(LibraryFolder, "hutao.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		string sha256 = (await kura.Images(library.Id)).Single().Sha256;
		var phone = kura.OtherDevice();

		Assert.Equal(DeviceKind.This, (await SessionOf(kura.Client)).Device);
		var signedOut = await SessionOf(phone);
		Assert.Equal((DeviceKind.Other, false, false), (signedOut.Device, signedOut.SignedIn, signedOut.PasswordSet));
		Assert.Equal(HttpStatusCode.OK, (await phone.GetAsync("/api/status")).StatusCode);
		foreach (string address in new[] { "/api/libraries", $"/api/libraries/{library.Id}/images", $"/api/libraries/{library.Id}/thumbnails/{sha256}", "/api/events" })
		{
			using var response = await phone.GetAsync(address, HttpCompletionOption.ResponseHeadersRead);
			await KuraApp.Refused(response, HttpStatusCode.Unauthorized);
		}

		await KuraApp.Refused(await SignIn(phone, Password), HttpStatusCode.Conflict);
		await SetPassword(kura, Password);
		await KuraApp.Refused(await SignIn(phone, "wrong horse"), HttpStatusCode.Unauthorized);
		Assert.Equal(HttpStatusCode.NoContent, (await SignIn(phone, Password)).StatusCode);

		Assert.True((await SessionOf(phone)).SignedIn);
		Assert.Single((await KuraApp.Succeeded<ImagePageResponse>(await phone.GetAsync($"/api/libraries/{library.Id}/images"))).Images);
		Assert.Equal(HttpStatusCode.OK, (await phone.GetAsync($"/api/libraries/{library.Id}/thumbnails/{sha256}")).StatusCode);
		Assert.Equal(HttpStatusCode.OK, (await kura.Client.GetAsync("/api/libraries")).StatusCode);

		Assert.Equal(HttpStatusCode.NoContent, (await phone.DeleteAsync("/api/session")).StatusCode);
		await KuraApp.Refused(await phone.GetAsync("/api/libraries"), HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Another_device_cant_change_anything_signed_in_or_not_while_this_pc_can()
	{
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 0);
		await SetPassword(kura, Password);
		var phone = kura.OtherDevice();

		async Task EveryChangeIsRefused()
		{
			foreach (var change in Changes())
			{
				await KuraApp.Refused(await phone.SendAsync(change), HttpStatusCode.Forbidden);
			}
		}

		HttpRequestMessage[] Changes() =>
		[
			new(HttpMethod.Post, $"/api/libraries/{library.Id}/tidy"),
			new(HttpMethod.Patch, $"/api/libraries/{library.Id}") { Content = JsonContent.Create(new ChangeLibraryRequest(false, null), options: KuraApp.Json) },
			new(HttpMethod.Delete, $"/api/libraries/{library.Id}"),
			new(HttpMethod.Post, "/api/folders/choose") { Content = JsonContent.Create(new ChooseFolderRequest(null)) },
			new(HttpMethod.Put, "/api/session/password") { Content = JsonContent.Create(new PasswordRequest("another horse")) },
			new(HttpMethod.Delete, "/api/session/password"),
			new(HttpMethod.Post, "/api/session/sign-out-everywhere"),
		];

		await EveryChangeIsRefused();
		Assert.Equal(HttpStatusCode.NoContent, (await SignIn(phone, Password)).StatusCode);
		await EveryChangeIsRefused();

		Assert.True((await SessionOf(phone)).SignedIn);
		Assert.True((await kura.Library(library.Id)).Ratings);
		Assert.Equal(HttpStatusCode.OK, (await kura.Client.PatchAsJsonAsync($"/api/libraries/{library.Id}", new ChangeLibraryRequest(false, null), KuraApp.Json)).StatusCode);
		Assert.False((await kura.Library(library.Id)).Ratings);
	}

	[Fact]
	public async Task Wrong_passwords_from_one_address_stop_it_signing_in_for_ten_minutes_after_five()
	{
		var clock = new TestClock(new DateTimeOffset(2026, 12, 23, 20, 0, 0, TimeSpan.Zero));
		var kura = Start(time: clock);
		await SetPassword(kura, Password);
		var phone = kura.OtherDevice();

		for (int tried = 0; tried < SignInAttempts.Allowed; tried++)
		{
			await KuraApp.Refused(await SignIn(phone, "wrong horse"), HttpStatusCode.Unauthorized);
		}

		await KuraApp.Refused(await SignIn(phone, Password), HttpStatusCode.TooManyRequests);
		Assert.Equal(HttpStatusCode.NoContent, (await SignIn(kura.OtherDevice("192.168.1.51"), Password)).StatusCode);

		clock.Skip(SignInAttempts.Window);
		Assert.Equal(HttpStatusCode.NoContent, (await SignIn(phone, Password)).StatusCode);
	}

	[Fact]
	public async Task Wrong_passwords_sent_all_at_once_are_tried_one_at_a_time_so_no_more_than_five_get_through()
	{
		var kura = Start();
		await SetPassword(kura, Password);
		var phone = kura.OtherDevice();

		var responses = await Task.WhenAll(Enumerable.Range(0, SignInAttempts.Allowed * 3).Select(_ => SignIn(phone, "wrong horse")));

		Assert.Equal(SignInAttempts.Allowed, responses.Count(response => response.StatusCode == HttpStatusCode.Unauthorized));
		Assert.All(responses, response => Assert.Contains(response.StatusCode, new[] { HttpStatusCode.Unauthorized, HttpStatusCode.TooManyRequests }));
		await KuraApp.Refused(await SignIn(phone, Password), HttpStatusCode.TooManyRequests);
	}

	[Fact]
	public async Task Signing_every_device_out_changing_the_password_or_removing_it_signs_out_a_device_signed_in_before()
	{
		var kura = Start();
		await SetPassword(kura, Password);
		var phone = kura.OtherDevice();

		Assert.Equal(HttpStatusCode.NoContent, (await SignIn(phone, Password)).StatusCode);
		Assert.Equal(HttpStatusCode.NoContent, (await kura.Client.PostAsync("/api/session/sign-out-everywhere", null)).StatusCode);
		await KuraApp.Refused(await phone.GetAsync("/api/libraries"), HttpStatusCode.Unauthorized);

		Assert.Equal(HttpStatusCode.NoContent, (await SignIn(phone, Password)).StatusCode);
		await SetPassword(kura, "another horse");
		await KuraApp.Refused(await phone.GetAsync("/api/libraries"), HttpStatusCode.Unauthorized);
		await KuraApp.Refused(await SignIn(phone, Password), HttpStatusCode.Unauthorized);

		Assert.Equal(HttpStatusCode.NoContent, (await SignIn(phone, "another horse")).StatusCode);
		Assert.Equal(HttpStatusCode.NoContent, (await kura.Client.DeleteAsync("/api/session/password")).StatusCode);
		await KuraApp.Refused(await phone.GetAsync("/api/libraries"), HttpStatusCode.Unauthorized);
		await KuraApp.Refused(await SignIn(phone, "another horse"), HttpStatusCode.Conflict);
		Assert.False((await SessionOf(kura.Client)).PasswordSet);
	}

	[Fact]
	public async Task A_password_shorter_than_eight_characters_is_refused()
	{
		var kura = Start();

		await KuraApp.Refused(await kura.Client.PutAsJsonAsync("/api/session/password", new PasswordRequest("short")), HttpStatusCode.BadRequest);
		Assert.False((await SessionOf(kura.Client)).PasswordSet);
	}

	[Fact]
	public async Task A_signed_in_device_stays_signed_in_when_kura_starts_again()
	{
		var cookies = new CookieContainer();
		var kura = Start();
		await SetPassword(kura, Password);
		Assert.Equal(HttpStatusCode.NoContent, (await SignIn(kura.OtherDevice(cookies: cookies), Password)).StatusCode);
		await StopAsync(kura);

		var again = Start();

		Assert.Equal(HttpStatusCode.OK, (await again.OtherDevice(cookies: cookies).GetAsync("/api/libraries")).StatusCode);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task With_the_network_on_the_machines_own_name_and_addresses_are_allowed_hosts_and_other_names_never_are(bool network)
	{
		var kura = Start(network: network);
		string address = NetworkHosts.All().Skip(1).First(host => host != "127.0.0.1");

		Assert.Equal(network, (await SessionOf(kura.Client)).Network);
		Assert.Equal(HttpStatusCode.OK, await StatusFor(kura, "localhost"));
		Assert.Equal(HttpStatusCode.OK, await StatusFor(kura, "127.0.0.1"));
		Assert.Equal(network ? HttpStatusCode.OK : HttpStatusCode.BadRequest, await StatusFor(kura, NetworkHosts.MachineName));
		Assert.Equal(network ? HttpStatusCode.OK : HttpStatusCode.BadRequest, await StatusFor(kura, address));
		Assert.Equal(HttpStatusCode.BadRequest, await StatusFor(kura, "kura.attacker.example"));
	}

	private static async Task<HttpStatusCode> StatusFor(KuraApp kura, string host)
	{
		var request = new HttpRequestMessage(HttpMethod.Get, "/api/status");
		request.Headers.Host = host;
		return (await kura.Client.SendAsync(request)).StatusCode;
	}

	private static async Task<SessionResponse> SessionOf(HttpClient client) =>
		(await client.GetFromJsonAsync<SessionResponse>("/api/session", KuraApp.Json))!;

	private static Task<HttpResponseMessage> SignIn(HttpClient client, string password) =>
		client.PostAsJsonAsync("/api/session", new PasswordRequest(password));

	private static async Task SetPassword(KuraApp kura, string password) =>
		Assert.Equal(HttpStatusCode.NoContent, (await kura.Client.PutAsJsonAsync("/api/session/password", new PasswordRequest(password))).StatusCode);
}
