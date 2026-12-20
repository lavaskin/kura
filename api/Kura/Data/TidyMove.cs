namespace Kura.Data;

public sealed class TidyMove
{
	public int TidyMoveId { get; set; }

	public int FileId { get; set; }

	public LibraryFile? File { get; set; }

	public required string From { get; set; }

	public required string To { get; set; }
}
