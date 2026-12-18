namespace Kura.Indexing;

public sealed class UnreadableException(string reason, string? detail = null) : Exception(detail ?? reason)
{
	public const string CutOffOrCorrupt = "The file is cut off or corrupt.";

	public string Reason { get; } = reason;
}
