namespace Kura.Data;

public sealed class LibrarySettings
{
	public const int Id = 1;

	public int LibrarySettingsId { get; set; }

	public bool Ratings { get; set; }

	public int DefaultCategoryId { get; set; }

	public Category? DefaultCategory { get; set; }
}
