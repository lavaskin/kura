using System.Net;

namespace Kura.Devices;

public static class Device
{
	public static bool IsThisPc(HttpContext context) =>
		context.Connection.RemoteIpAddress is not { } address
		|| IPAddress.IsLoopback(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address);
}
