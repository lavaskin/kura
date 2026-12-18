namespace Kura;

public sealed class KuraOptions
{
	public const string Section = "Kura";

	public string? ConfigFolder { get; set; }

	public string? PauseCommand { get; set; }

	public string ConfigFolderOrDefault() => string.IsNullOrWhiteSpace(ConfigFolder)
		? Path.Combine(XdgConfigHome(), "kura")
		: FolderPaths.ExpandHome(ConfigFolder, FolderPaths.Home);

	private static string XdgConfigHome()
	{
		string? configured = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
		return !string.IsNullOrWhiteSpace(configured) && Path.IsPathRooted(configured)
			? configured
			: Path.Combine(FolderPaths.Home, ".config");
	}
}
