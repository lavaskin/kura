namespace Kura.Indexing;

public sealed class UnreadableException(string reason, bool inFile, string? detail = null) : Exception(detail ?? reason)
{
	public const string CutOffOrCorrupt = "The file is cut off or corrupt.";

	public string Reason { get; } = reason;

	public bool InFile { get; } = inFile;

	public static UnreadableException Corrupt(string? detail = null) => new(CutOffOrCorrupt, inFile: true, detail);
}
