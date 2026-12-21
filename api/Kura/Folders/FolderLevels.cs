using Kura.Data;

namespace Kura.Folders;

public static class FolderLevels
{
	public static bool Save(IEnumerable<Category> categories, LibrarySettings settings, IReadOnlyList<int> levels, bool nested, int? fallback)
	{
		bool changed = settings.NestedLevels != nested || settings.FallbackCategoryId != fallback;
		var ordered = levels.ToList();
		foreach (var category in categories)
		{
			int level = ordered.IndexOf(category.CategoryId);
			int? folderLevel = level < 0 ? null : level + 1;
			changed |= category.FolderLevel != folderLevel;
			category.FolderLevel = folderLevel;
		}

		settings.NestedLevels = nested;
		settings.FallbackCategoryId = fallback;
		return changed;
	}
}
