using System.Text.RegularExpressions;

namespace Kura.Folders;

public sealed record PlacedFile(int FileId, string Path);

public sealed record ArchivedImage(int ImageId, IReadOnlySet<int> First, IReadOnlySet<int> Second, IReadOnlyList<PlacedFile> Files);

public sealed record FolderRename(int TagId, string From, string To);

public sealed partial class Places
{
	public const string Unsorted = "unsorted";

	private readonly IReadOnlyDictionary<int, string> _names;
	private readonly IReadOnlyList<string> _levels;
	private readonly Func<string, bool> _canHold;
	private readonly bool _second;
	private readonly Dictionary<int, Dictionary<string, int>> _ranks = [];
	private readonly Dictionary<int, Dictionary<string, int>> _named = [];
	private readonly Dictionary<Holder, Dictionary<string, int>> _held = [];
	private readonly Dictionary<Holder, int> _counted = [];
	private readonly Dictionary<string, int> _inside = new(StringComparer.Ordinal);
	private readonly Dictionary<int, string?> _matched = [];
	private readonly Dictionary<int, string> _firstFolders = [];
	private readonly Dictionary<(int First, int Second), string> _secondFolders = [];
	private readonly Dictionary<int, string> _aloneFolders = [];

	public Places(
		IEnumerable<ArchivedImage> archived,
		IReadOnlyDictionary<int, string> names,
		IReadOnlyDictionary<int, IReadOnlyList<string>> aliases,
		Func<string, bool> inbox,
		Func<string, bool> canHoldTag,
		IReadOnlyList<string> levels)
	{
		_names = names;
		_levels = levels;
		_canHold = CanHold;
		_second = levels.Count > 1;
		foreach (var (tag, name) in names)
		{
			_ranks[tag] = RanksOf(name, aliases.GetValueOrDefault(tag) ?? []);
		}

		foreach (var image in archived)
		{
			var folders = image.Files
				.Select(file => LibraryFolders.FolderOf(file.Path))
				.Where(folder => folder != LibraryFolders.Root && !inbox(folder))
				.ToList();
			var chain = folders
				.SelectMany(folder => LibraryFolders.Chain(folder).Skip(1))
				.Where(CanHold)
				.Distinct(StringComparer.Ordinal)
				.ToList();
			foreach (string folder in folders.SelectMany(folder => new[] { AncestorAt(folder, 1), AncestorAt(folder, 2) }).Distinct(StringComparer.Ordinal))
			{
				_inside[folder] = _inside.GetValueOrDefault(folder) + 1;
			}

			int? first = image.First.Count == 1 ? image.First.Single() : null;
			if (first is { } only)
			{
				Name(only, chain);
				Hold(new Holder(only, null), folders, 1);
			}

			if (_second && image.Second.Count == 1)
			{
				int second = image.Second.Single();
				Name(second, chain);
				if (image.First.Count == 0)
				{
					Hold(new Holder(null, second), folders, 1);
				}
				else if (first is { } within)
				{
					Hold(new Holder(within, second), folders, 2);
				}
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
			folder = _firstFolders[first] = Free(NameOf(first), 0);
		}

		return folder;
	}

	public string FolderOf(int first, int second)
	{
		if (!_secondFolders.TryGetValue((first, second), out string? folder))
		{
			folder = _secondFolders[(first, second)] = Free($"{FolderOf(first)}/{NameOf(second)}", 1);
		}

		return folder;
	}

	public string FolderOfAlone(int second)
	{
		if (!_aloneFolders.TryGetValue(second, out string? folder))
		{
			folder = _aloneFolders[second] = Free(NameOf(second), 1);
		}

		return folder;
	}

	public List<FolderRename> Renames()
	{
		var renames = new List<FolderRename>();
		foreach (var (holder, held) in _held)
		{
			int tag = holder.Second ?? holder.First!.Value;
			var most = held.OrderByDescending(count => count.Value).ThenBy(count => count.Key, StringComparer.Ordinal).First();
			if (Matched(tag) is not null || most.Value * 2 <= _counted[holder] || most.Value * 2 <= _inside[most.Key])
			{
				continue;
			}

			string to = holder switch
			{
				{ First: { } first, Second: { } second } => FolderOf(first, second),
				{ First: { } first } => FolderOf(first),
				_ => FolderOfAlone(tag),
			};
			if (to != most.Key)
			{
				renames.Add(new FolderRename(tag, most.Key, to));
			}
		}

		return [.. renames.OrderBy(rename => rename.From, StringComparer.Ordinal)];
	}

	private static string KeyOf(string name) => FolderReviewer.KeyOf(FolderNameOf(name));

	private static Dictionary<string, int> RanksOf(string name, IEnumerable<string> aliases)
	{
		var ranks = new Dictionary<string, int>(StringComparer.Ordinal) { [KeyOf(name)] = 0 };
		foreach (string alias in aliases)
		{
			ranks.TryAdd(KeyOf(alias), 1);
		}

		foreach (string key in ranks.Keys.ToList())
		{
			if (Qualifier().Match(key) is { Success: true, Index: > 0 } qualifier)
			{
				ranks.TryAdd(key[..qualifier.Index], 2);
			}
		}

		return ranks;
	}

	private void Name(int tag, IEnumerable<string> chain)
	{
		var ranks = _ranks[tag];
		foreach (string folder in chain.Where(folder => ranks.ContainsKey(KeyOf(LibraryFolders.NameOf(folder)))))
		{
			Count(_named, tag, folder);
		}
	}

	private void Hold(Holder holder, IEnumerable<string> folders, int depth)
	{
		_counted[holder] = _counted.GetValueOrDefault(holder) + 1;
		var holding = folders
			.Where(folder => LibraryFolders.DepthOf(folder) >= depth)
			.Select(folder => AncestorAt(folder, depth))
			.Where(folder => LibraryFolders.Chain(folder).Skip(1).All(_canHold))
			.Distinct(StringComparer.Ordinal);
		foreach (string folder in holding)
		{
			Count(_held, holder, folder);
		}
	}

	private string NameOf(int tag) => Matched(tag) ?? FolderNameOf(_names[tag]);

	private string? Matched(int tag)
	{
		if (!_matched.TryGetValue(tag, out string? name))
		{
			var ranks = _ranks[tag];
			name = _matched[tag] = _named.GetValueOrDefault(tag) is { Count: > 0 } named
				? LibraryFolders.NameOf(named
					.OrderByDescending(count => count.Value)
					.ThenBy(count => ranks[KeyOf(LibraryFolders.NameOf(count.Key))])
					.ThenBy(count => count.Key, StringComparer.Ordinal)
					.First().Key)
				: null;
		}

		return name;
	}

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

	[GeneratedRegex(@"_\([^)]*\)$")]
	private static partial Regex Qualifier();

	private readonly record struct Holder(int? First, int? Second);
}
