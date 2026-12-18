using System.Net;
using System.Net.Http.Json;
using System.Text;
using Kura.Models;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Kura.Tests.Integration;

public sealed class ApiErrorTests(KuraFactory factory) : IClassFixture<KuraFactory>
{
	private readonly HttpClient _client = factory
		.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
			services.AddControllers().AddApplicationPart(typeof(FailingController).Assembly)))
		.CreateClient();

	[Fact]
	public async Task An_unexpected_failure_is_a_500_with_an_error_body_that_keeps_the_exception_to_the_log()
	{
		var response = await _client.GetAsync("/api/failing");

		Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
		var error = await ErrorIn(response);
		Assert.DoesNotContain(FailingController.Secret, error);
	}

	[Fact]
	public async Task A_wrong_method_for_an_api_address_is_a_405_with_an_error_body()
	{
		var response = await _client.DeleteAsync("/api/status");

		Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
		await ErrorIn(response);
	}

	[Fact]
	public async Task A_body_that_cant_be_read_is_a_400_with_an_error_body()
	{
		var response = await _client.PostAsync("/api/failing", new StringContent("""{ "count": "many" }""", Encoding.UTF8, "application/json"));

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		await ErrorIn(response);
	}

	[Fact]
	public async Task A_body_that_isnt_json_is_a_415_with_an_error_body()
	{
		var response = await _client.PostAsync("/api/failing", new StringContent("count=1", Encoding.UTF8, "text/plain"));

		Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
		await ErrorIn(response);
	}

	private static async Task<string> ErrorIn(HttpResponseMessage response)
	{
		var body = await response.Content.ReadFromJsonAsync<ErrorResponse>();
		Assert.False(string.IsNullOrWhiteSpace(body?.Error));
		return body.Error;
	}
}
