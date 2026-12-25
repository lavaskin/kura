namespace Kura.Data;

public sealed class AddedFile
{
	public required string Sha256 { get; set; }

	public int AdditionId { get; set; }

	public Addition? Addition { get; set; }

	public required string Path { get; set; }

	public string? Source { get; set; }
}
