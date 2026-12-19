namespace Kura.Data;

public sealed class LibrarySettings
{
	public int LibrarySettingsId { get; set; }

	public bool Ratings { get; set; }

	public int DefaultCategoryId { get; set; }

	public bool NestedLevels { get; set; } = true;

	public Category? DefaultCategory { get; set; }
}
