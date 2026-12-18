namespace Kura.Data;

public sealed class DeletedImage
{
	public required string Sha256 { get; set; }

	public DateTime DateDeleted { get; set; }
}
