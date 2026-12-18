namespace Kura.Data;

public sealed class TagAlias
{
	public required string Name { get; set; }

	public int TagId { get; set; }

	public Tag? Tag { get; set; }
}
