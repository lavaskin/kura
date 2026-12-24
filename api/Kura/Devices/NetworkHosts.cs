using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Kura.Devices;

public static class NetworkHosts
{
	public static string MachineName => $"{Environment.MachineName.ToLowerInvariant()}.local";

	public static IEnumerable<string> All() =>
	[
		MachineName,
		.. NetworkInterface.GetAllNetworkInterfaces()
			.Where(network => network.OperationalStatus == OperationalStatus.Up)
			.SelectMany(network => network.GetIPProperties().UnicastAddresses)
			.Where(unicast => unicast.Address.AddressFamily == AddressFamily.InterNetwork)
			.Select(unicast => unicast.Address.ToString()),
	];
}
