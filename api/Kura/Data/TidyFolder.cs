namespace Kura.Data;

public sealed class TidyFolder
{
	public required string Path { get; set; }

	public TidyFolderKind Kind { get; set; }
}
