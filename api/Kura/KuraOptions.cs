namespace Kura;

public sealed class KuraOptions
{
	public const string Section = "Kura";

	public string? ConfigFolder { get; set; }

	public bool Network { get; set; }

	public string? PauseCommand { get; set; }

	public TimeSpan? PauseCheckEvery { get; set; }

	public string? TrashFolder { get; set; }

	public string? DanbooruUrl { get; set; }

	public TimeSpan? DanbooruEvery { get; set; }

	public TimeSpan? KeepSortedAfter { get; set; }

	public TimeSpan? FileSettle { get; set; }

	public string ConfigFolderOrDefault() => string.IsNullOrWhiteSpace(ConfigFolder)
		? Path.Combine(XdgFolder("XDG_CONFIG_HOME", ".config"), "kura")
		: FolderPaths.ExpandHome(ConfigFolder, FolderPaths.Home);

	public string TrashFolderOrDefault() => string.IsNullOrWhiteSpace(TrashFolder)
		? Path.Combine(XdgFolder("XDG_DATA_HOME", ".local/share"), "Trash")
		: FolderPaths.ExpandHome(TrashFolder, FolderPaths.Home);

	private static string XdgFolder(string variable, string fallback)
	{
		string? configured = Environment.GetEnvironmentVariable(variable);
		return !string.IsNullOrWhiteSpace(configured) && Path.IsPathRooted(configured)
			? configured
			: Path.Combine(FolderPaths.Home, fallback);
	}
}
