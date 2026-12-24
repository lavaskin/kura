using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace Kura.Tests.Integration;

public static class OtherDevice
{
	public const string Header = "X-Test-Remote-Address";

	public const string Address = "192.168.1.50";

	public sealed class FromAddress(string address) : DelegatingHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			request.Headers.Add(Header, address);
			return base.SendAsync(request, cancellationToken);
		}
	}

	public sealed class RemoteAddressFromHeader : IStartupFilter
	{
		public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
		{
			app.Use((context, nextMiddleware) =>
			{
				if (context.Request.Headers.TryGetValue(Header, out var address))
				{
					context.Connection.RemoteIpAddress = IPAddress.Parse(address.ToString());
				}

				return nextMiddleware(context);
			});
			next(app);
		};
	}
}
