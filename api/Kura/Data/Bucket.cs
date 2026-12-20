namespace Kura.Data;

public sealed class Bucket
{
	public int Position { get; set; }

	public int TagId { get; set; }

	public Tag? Tag { get; set; }
}
