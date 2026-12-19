namespace Kura.Desktop;

public static class DesktopSession
{
	public const string BusSetting = "DBUS_SESSION_BUS_ADDRESS";

	public const string NoSession = "kura isn't running in a desktop session.";

	public static string? BusAddress(IConfiguration configuration) =>
		configuration[BusSetting] is { } address && !string.IsNullOrWhiteSpace(address) ? address : null;
}
