namespace Kura;

public sealed class KuraOptions
{
	public const string Section = "Kura";

	public string? ConfigFolder { get; set; }

	public string? PauseCommand { get; set; }

	public string ConfigFolderOrDefault() => string.IsNullOrWhiteSpace(ConfigFolder)
		? Path.Combine(XdgConfigHome(), "kura")
		: ConfigFolder.StartsWith("~/", StringComparison.Ordinal)
			? Path.Join(Home(), ConfigFolder[1..])
			: ConfigFolder;

	private static string XdgConfigHome()
	{
		string? configured = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
		return !string.IsNullOrWhiteSpace(configured) && Path.IsPathRooted(configured)
			? configured
			: Path.Combine(Home(), ".config");
	}

	private static string Home() => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
}
