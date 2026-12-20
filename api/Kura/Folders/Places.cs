namespace Kura.Folders;

public sealed record PlacedFile(int FileId, string Path);

public sealed record ArchivedImage(int ImageId, IReadOnlySet<int> First, IReadOnlySet<int> Second, IReadOnlyList<PlacedFile> Files);

public sealed class Places
{
	public const string Unsorted = "unsorted";

	private readonly IReadOnlyDictionary<int, string> _names;
	private readonly bool _second;
	private readonly Dictionary<int, Dictionary<string, int>> _firstCounts = [];
	private readonly Dictionary<(int First, int Second), Dictionary<string, int>> _secondCounts = [];
	private readonly Dictionary<int, string> _firstFolders = [];
	private readonly Dictionary<(int First, int Second), string> _secondFolders = [];

	public Places(
		IEnumerable<ArchivedImage> archived,
		IReadOnlyDictionary<int, string> names,
		Func<string, bool> inbox,
		Func<string, bool> canHoldTag,
		bool second)
	{
		_names = names;
		_second = second;
		foreach (var image in archived.Where(image => image.First.Count == 1))
		{
			int first = image.First.Single();
			var folders = image.Files
				.Select(file => LibraryFolders.FolderOf(file.Path))
				.Where(folder => folder != LibraryFolders.Root && !inbox(folder))
				.ToList();
			foreach (string top in folders.Select(folder => AncestorAt(folder, 1)).Where(CanHold).Distinct(StringComparer.Ordinal))
			{
				Count(_firstCounts, first, top);
			}

			if (!second || image.Second.Count != 1)
			{
				continue;
			}

			var inners = folders
				.Select(folder => AncestorAt(folder, 2))
				.Where(inner => CanHold(AncestorAt(inner, 1)) && CanHold(inner))
				.Distinct(StringComparer.Ordinal);
			foreach (string inner in inners)
			{
				Count(_secondCounts, (first, image.Second.Single()), inner);
			}
		}

		bool CanHold(string folder) => folder != Unsorted && canHoldTag(folder);
	}

	public static string FolderNameOf(string tagName)
	{
		string name = string.Join(' ', tagName.Replace('_', ' ').Replace('/', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries));
		return name.Length == 0 ? "_" : name.StartsWith('.') ? $"_{name}" : name;
	}

	public string Of(ArchivedImage image)
	{
		if (image.First.Count != 1)
		{
			return Unsorted;
		}

		int first = image.First.Single();
		return _second && image.Second.Count == 1 ? FolderOf(first, image.Second.Single()) : FolderOf(first);
	}

	public string FolderOf(int first)
	{
		if (!_firstFolders.TryGetValue(first, out string? folder))
		{
			string named = FolderNameOf(_names[first]);
			folder = _firstFolders[first] = Most(_firstCounts.GetValueOrDefault(first), named) ?? named;
		}

		return folder;
	}

	public string FolderOf(int first, int second)
	{
		if (!_secondFolders.TryGetValue((first, second), out string? folder))
		{
			string within = FolderOf(first);
			string named = $"{within}/{FolderNameOf(_names[second])}";
			var inside = _secondCounts.GetValueOrDefault((first, second))?
				.Where(count => count.Key == within || LibraryFolders.ParentOf(count.Key) == within)
				.ToDictionary(StringComparer.Ordinal);
			string? most = Most(inside, named);
			folder = _secondFolders[(first, second)] = most is null || most == within ? named : most;
		}

		return folder;
	}

	private static string? Most(Dictionary<string, int>? counts, string named) =>
		counts is null || counts.Count == 0
			? null
			: counts
				.OrderByDescending(count => count.Value)
				.ThenBy(count => FolderReviewer.KeyOf(LibraryFolders.NameOf(count.Key)) == FolderReviewer.KeyOf(LibraryFolders.NameOf(named)) ? 0 : 1)
				.ThenBy(count => LibraryFolders.DepthOf(count.Key))
				.ThenBy(count => count.Key, StringComparer.Ordinal)
				.First().Key;

	private static string AncestorAt(string folder, int depth)
	{
		int slash = -1;
		for (int found = 0; found < depth; found++)
		{
			slash = folder.IndexOf('/', slash + 1);
			if (slash < 0)
			{
				return folder;
			}
		}

		return folder[..slash];
	}

	private static void Count<TKey>(Dictionary<TKey, Dictionary<string, int>> counts, TKey key, string folder)
		where TKey : notnull
	{
		if (!counts.TryGetValue(key, out var folders))
		{
			folders = counts[key] = new Dictionary<string, int>(StringComparer.Ordinal);
		}

		folders[folder] = folders.GetValueOrDefault(folder) + 1;
	}
}
