using Kura.Indexing;

namespace Kura.Data;

public sealed class LibrarySettings
{
	public int LibrarySettingsId { get; set; }

	public bool Ratings { get; set; }

	public int DefaultCategoryId { get; set; }

	public bool NestedLevels { get; set; } = true;

	public int? FallbackCategoryId { get; set; }

	public bool KeepSorted { get; set; }

	public int SimilarAlike { get; set; } = PerceptualHashes.DefaultAlike;

	public LookUpFrom LookUpFrom { get; set; }

	public bool LookUpAutomatically { get; set; }

	public bool SuggestExistingOnly { get; set; }

	public DateTime? LastTidyAt { get; set; }

	public DateTime? LastImportAt { get; set; }

	public Category? DefaultCategory { get; set; }

	public Category? FallbackCategory { get; set; }
}
