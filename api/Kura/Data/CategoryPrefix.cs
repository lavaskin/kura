namespace Kura.Data;

public sealed class CategoryPrefix
{
	public required string Name { get; set; }

	public int CategoryId { get; set; }

	public Category? Category { get; set; }
}
