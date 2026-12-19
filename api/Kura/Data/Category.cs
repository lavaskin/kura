namespace Kura.Data;

public sealed class Category
{
	public int CategoryId { get; set; }

	public required string Name { get; set; }

	public CategoryColour Colour { get; set; }

	public int Position { get; set; }

	public int? FolderLevel { get; set; }

	public List<CategoryPrefix> Prefixes { get; } = [];
}
