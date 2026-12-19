namespace Kura.Data;

public sealed class Tag
{
	public int TagId { get; set; }

	public required string Name { get; set; }

	public int CategoryId { get; set; }

	public Category? Category { get; set; }

	public string Description { get; set; } = "";

	public DateTime DateAdded { get; set; }

	public List<TagAlias> Aliases { get; } = [];
}
