using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kura.Http;

public static class ApiJson
{
	public static IMvcBuilder AddApiJson(this IMvcBuilder mvc)
	{
		mvc.Services.ConfigureHttpJsonOptions(options => Configure(options.SerializerOptions));
		return mvc.AddJsonOptions(options => Configure(options.JsonSerializerOptions));
	}

	private static void Configure(JsonSerializerOptions options) =>
		options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
}
