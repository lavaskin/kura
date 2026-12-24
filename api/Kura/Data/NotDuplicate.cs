namespace Kura.Data;

public sealed class NotDuplicate
{
	public required string Sha256 { get; set; }

	public required string OtherSha256 { get; set; }
}
