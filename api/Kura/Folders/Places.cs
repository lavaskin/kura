namespace Kura.Folders;

public sealed record PlacedFile(int FileId, string Path);

public sealed record ArchivedImage(int ImageId, IReadOnlySet<int> First, IReadOnlySet<int> Second, IReadOnlyList<PlacedFile> Files);

public sealed class Places
{
	public const string Unsorted = "unsorted";

	private readonly IReadOnlyDictionary<int, string> _names;
	private readonly IReadOnlyList<string> _levels;
	private readonly Func<string, bool> _canHold;
	private readonly bool _second;
	private readonly Dictionary<int, Dictionary<string, int>> _firstCounts = [];
	private readonly Dictionary<(int First, int Second), Dictionary<string, int>> _secondCounts = [];
	private readonly Dictionary<int, Dictionary<string, int>> _aloneCounts = [];
	private readonly Dictionary<int, HashSet<int>> _secondsOf = [];
	private readonly Dictionary<int, string> _firstFolders = [];
	private readonly Dictionary<(int First, int Second), string> _secondFolders = [];
	private readonly Dictionary<int, string> _aloneFolders = [];

	public Places(
		IEnumerable<ArchivedImage> archived,
		IReadOnlyDictionary<int, string> names,
		Func<string, bool> inbox,
		Func<string, bool> canHoldTag,
		IReadOnlyList<string> levels)
	{
		_names = names;
		_levels = levels;
		_canHold = CanHold;
		_second = levels.Count > 1;
		foreach (var image in archived.Where(image => image.First.Count == 1 || (_second && image.First.Count == 0 && image.Second.Count == 1)))
		{
			var folders = image.Files
				.Select(file => LibraryFolders.FolderOf(file.Path))
				.Where(folder => folder != LibraryFolders.Root && !inbox(folder))
				.ToList();
			var tops = folders.Select(folder => AncestorAt(folder, 1)).Where(CanHold).Distinct(StringComparer.Ordinal).ToList();
			if (image.First.Count == 0)
			{
				foreach (string top in tops)
				{
					Count(_aloneCounts, image.Second.Single(), top);
				}

				continue;
			}

			int first = image.First.Single();
			foreach (string top in tops)
			{
				Count(_firstCounts, first, top);
			}

			if (_second)
			{
				if (!_secondsOf.TryGetValue(first, out var seconds))
				{
					seconds = _secondsOf[first] = [];
				}

				seconds.UnionWith(image.Second);
			}

			if (!_second || image.Second.Count != 1)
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
		if (image.First.Count == 0 && _second && image.Second.Count == 1)
		{
			return FolderOfAlone(image.Second.Single());
		}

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
			string named = Free(FolderNameOf(_names[first]), 0);
			var seconds = _secondsOf.GetValueOrDefault(first)?
				.Select(second => KeyOfTag(_names[second]))
				.Where(key => key != KeyOfTag(_names[first]))
				.ToHashSet(StringComparer.Ordinal);
			var counts = _firstCounts.GetValueOrDefault(first)?
				.Where(count => seconds?.Contains(FolderReviewer.KeyOf(count.Key)) != true)
				.ToDictionary(StringComparer.Ordinal);
			folder = _firstFolders[first] = Most(counts, named) ?? named;
		}

		return folder;
	}

	public string FolderOf(int first, int second)
	{
		if (!_secondFolders.TryGetValue((first, second), out string? folder))
		{
			string within = FolderOf(first);
			string named = Free($"{within}/{FolderNameOf(_names[second])}", 1);
			var inside = _secondCounts.GetValueOrDefault((first, second))?
				.Where(count => count.Key == within || LibraryFolders.ParentOf(count.Key) == within)
				.ToDictionary(StringComparer.Ordinal);
			string? most = Most(inside, named);
			folder = _secondFolders[(first, second)] = most is null || most == within ? named : most;
		}

		return folder;
	}

	public string FolderOfAlone(int second)
	{
		if (!_aloneFolders.TryGetValue(second, out string? folder))
		{
			string named = Free(FolderNameOf(_names[second]), 1);
			folder = _aloneFolders[second] = Most(_aloneCounts.GetValueOrDefault(second), named) ?? named;
		}

		return folder;
	}

	private static string KeyOfTag(string tagName) => FolderReviewer.KeyOf(FolderNameOf(tagName));

	private string Free(string named, int level)
	{
		string category = FolderNameOf(_levels[level]);
		string free = named;
		for (int tried = 1; !_canHold(free); tried++)
		{
			free = tried == 1 ? $"{named} ({category})" : $"{named} ({category} {tried})";
		}

		return free;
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
