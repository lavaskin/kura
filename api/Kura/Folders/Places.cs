using System.Text.RegularExpressions;
using Kura.Data;
using Kura.Tags;
using Microsoft.EntityFrameworkCore;

namespace Kura.Folders;

public sealed record PlacedFile(int FileId, string Path);

public sealed record ArchivedImage(
	int ImageId,
	IReadOnlySet<int> First,
	IReadOnlySet<int> Second,
	IReadOnlySet<int> Fallback,
	IReadOnlyList<PlacedFile> Files);

public sealed record FolderRename(int TagId, string From, string To);

public sealed partial class Places
{
	public const string Unsorted = "unsorted";

	private readonly IReadOnlyList<ArchivedImage> _archived;
	private readonly Dictionary<int, ArchivedImage> _byId;
	private readonly IReadOnlyDictionary<int, string> _names;
	private readonly IReadOnlyList<string> _categories;
	private readonly bool _second;
	private readonly int? _fallbackLevel;
	private readonly Dictionary<int, Dictionary<string, int>> _ranks = [];
	private readonly Dictionary<int, Dictionary<string, int>> _named = [];
	private readonly Dictionary<Owner, Dictionary<string, int>> _held = [];
	private readonly Dictionary<Owner, int> _counted = [];
	private readonly Dictionary<string, int> _inside = new(StringComparer.Ordinal);
	private readonly Dictionary<int, string?> _matched = [];
	private readonly Dictionary<Owner, string> _folders = [];

	public Places(
		IReadOnlyList<ArchivedImage> archived,
		IReadOnlyDictionary<int, string> names,
		IReadOnlyDictionary<int, IReadOnlyList<string>> aliases,
		ImportedFolders imported,
		IReadOnlyList<string> levels,
		string? fallbackCategory)
	{
		_archived = archived;
		_byId = archived.ToDictionary(image => image.ImageId);
		_names = names;
		_categories = fallbackCategory is null ? levels : [.. levels, fallbackCategory];
		_second = levels.Count > 1;
		_fallbackLevel = fallbackCategory is null ? null : levels.Count;
		Imported = imported;
		foreach (var (tag, name) in names)
		{
			_ranks[tag] = RanksOf(name, aliases.GetValueOrDefault(tag) ?? []);
		}

		foreach (var image in archived)
		{
			var folders = image.Files
				.Select(file => LibraryFolders.FolderOf(file.Path))
				.Where(folder => folder != LibraryFolders.Root && !imported.IsInbox(folder))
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

			if (image.First.Count == 1)
			{
				Name(image.First.Single(), chain);
			}

			if (_second && image.Second.Count == 1)
			{
				Name(image.Second.Single(), chain);
			}

			if (_fallbackLevel is not null && image.Fallback.Count == 1)
			{
				Name(image.Fallback.Single(), chain);
			}

			if (OwnerOf(image) is { } owner)
			{
				Hold(owner, folders);
				if (owner.Within is { } within)
				{
					Hold(new Owner(within, 0, null), folders);
				}
			}
		}
	}

	public ImportedFolders Imported { get; }

	public static async Task<Places?> LoadAsync(LibraryDb db, CancellationToken cancellation)
	{
		await using var transaction = db.Database.CurrentTransaction is null
			? await db.BeginReadTransactionAsync(cancellation)
			: null;
		var levels = await PlaceLevels.ReadAsync(db, cancellation);
		if (levels.Count == 0)
		{
			return null;
		}

		int? fallback = await db.Settings.Select(s => s.FallbackCategoryId).SingleAsync(cancellation);
		List<int> placing = fallback is { } category ? [.. levels, category] : levels;
		var categories = await db.Categories
			.Where(c => placing.Contains(c.CategoryId))
			.ToDictionaryAsync(c => c.CategoryId, c => c.Name, cancellation);
		var tags = (await db.ImageTags
				.Where(t => t.Image!.Archived && placing.Contains(t.Tag!.CategoryId))
				.Select(t => new { t.ImageId, t.TagId, t.Tag!.CategoryId })
				.ToListAsync(cancellation))
			.ToLookup(t => t.ImageId);
		var files = (await db.Files
				.Where(f => f.ImageId != null && !f.Missing && f.Image!.Archived)
				.OrderBy(f => f.FileId)
				.Select(f => new { ImageId = f.ImageId!.Value, f.FileId, f.Path })
				.ToListAsync(cancellation))
			.GroupBy(f => f.ImageId);
		var names = await db.Tags.Where(t => placing.Contains(t.CategoryId)).ToDictionaryAsync(t => t.TagId, t => t.Name, cancellation);
		var aliases = (await db.TagAliases
				.Where(a => placing.Contains(a.Tag!.CategoryId))
				.Select(a => new { a.TagId, a.Name })
				.ToListAsync(cancellation))
			.GroupBy(a => a.TagId)
			.ToDictionary(group => group.Key, group => (IReadOnlyList<string>)[.. group.Select(a => a.Name)]);
		var graph = await TagGraph.OfLibraryAsync(db, cancellation);
		var archived = files
			.Select(image => new ArchivedImage(
				image.Key,
				graph.MostSpecific(tags[image.Key].Where(t => t.CategoryId == levels[0]).Select(t => t.TagId)),
				graph.MostSpecific(tags[image.Key].Where(t => levels.Count > 1 && t.CategoryId == levels[1]).Select(t => t.TagId)),
				graph.MostSpecific(tags[image.Key].Where(t => t.CategoryId == fallback).Select(t => t.TagId)),
				[.. image.Select(f => new PlacedFile(f.FileId, f.Path))]))
			.ToList();
		return new Places(
			archived,
			names,
			aliases,
			await ImportedFolders.ReadAsync(db, cancellation),
			[.. levels.Select(level => categories[level])],
			fallback is { } chosen ? categories[chosen] : null);
	}

	public static string FolderNameOf(string tagName)
	{
		string name = string.Join(' ', tagName.Replace('_', ' ').Replace('/', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries));
		return name.Length == 0 ? "_" : name.StartsWith('.') ? $"_{name}" : name;
	}

	public string Of(ArchivedImage image) => OwnerOf(image) is { } owner ? FolderOf(owner) : Unsorted;

	public string? Of(int imageId) => _byId.TryGetValue(imageId, out var image) ? Of(image) : null;

	public List<PlannedMove> Moves() => MovesOf(_archived);

	public List<PlannedMove> Moves(IReadOnlySet<int> imageIds) => MovesOf(_archived.Where(image => imageIds.Contains(image.ImageId)));

	public List<FolderRename> Renames()
	{
		var renames = new List<FolderRename>();
		var kept = _counted.Keys.Select(FolderOf).ToHashSet(StringComparer.Ordinal);
		foreach (var (owner, held) in _held)
		{
			var most = held.OrderByDescending(count => count.Value).ThenBy(count => count.Key, StringComparer.Ordinal).First();
			if (most.Value * 2 <= _counted[owner] || most.Value * 2 <= _inside[most.Key] || kept.Contains(most.Key))
			{
				continue;
			}

			string to = FolderOf(owner);
			if (LibraryFolders.NameOf(most.Key) != LibraryFolders.NameOf(to))
			{
				renames.Add(new FolderRename(owner.Tag, most.Key, to));
			}
		}

		return [.. renames.OrderBy(rename => rename.From, StringComparer.Ordinal)];
	}

	private static string MatchKeyOf(string name) => FolderReviewer.KeyOf(FolderNameOf(name));

	private static Dictionary<string, int> RanksOf(string name, IEnumerable<string> aliases)
	{
		var ranks = new Dictionary<string, int>(StringComparer.Ordinal) { [MatchKeyOf(name)] = 0 };
		foreach (string alias in aliases)
		{
			ranks.TryAdd(MatchKeyOf(alias), 1);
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

	private Owner? OwnerOf(ArchivedImage image)
	{
		int? second = _second && image.Second.Count == 1 ? image.Second.Single() : null;
		return image.First.Count switch
		{
			1 when second is { } character => new Owner(character, 1, image.First.Single()),
			1 => new Owner(image.First.Single(), 0, null),
			0 when second is { } alone => new Owner(alone, 1, null),
			0 when _fallbackLevel is { } level && image.Fallback.Count == 1 => new Owner(image.Fallback.Single(), level, null),
			_ => null,
		};
	}

	private string FolderOf(Owner owner)
	{
		if (!_folders.TryGetValue(owner, out string? folder))
		{
			string named = owner.Within is { } within ? $"{FolderOf(new Owner(within, 0, null))}/{NameOf(owner)}" : NameOf(owner);
			folder = _folders[owner] = Free(named, owner.Level);
		}

		return folder;
	}

	private List<PlannedMove> MovesOf(IEnumerable<ArchivedImage> images) =>
	[
		.. images.SelectMany(image =>
		{
			string place = Of(image);
			return image.Files
				.Where(file => LibraryFolders.FolderOf(file.Path) != place)
				.Select(file => new PlannedMove(file.FileId, image.ImageId, file.Path, place));
		}),
	];

	private bool CanHold(string folder) => folder != Unsorted && Imported.CanHoldTag(folder);

	private void Name(int tag, IEnumerable<string> chain)
	{
		var ranks = _ranks[tag];
		foreach (string folder in chain.Where(folder => ranks.ContainsKey(MatchKeyOf(LibraryFolders.NameOf(folder)))))
		{
			Count(_named, tag, folder);
		}
	}

	private void Hold(Owner owner, IEnumerable<string> folders)
	{
		int depth = owner.Within is null ? 1 : 2;
		_counted[owner] = _counted.GetValueOrDefault(owner) + 1;
		var holding = folders
			.Where(folder => LibraryFolders.DepthOf(folder) >= depth)
			.Select(folder => AncestorAt(folder, depth))
			.Where(folder => LibraryFolders.Chain(folder).Skip(1).All(CanHold))
			.Distinct(StringComparer.Ordinal);
		foreach (string folder in holding)
		{
			Count(_held, owner, folder);
		}
	}

	private string NameOf(Owner owner) =>
		Matched(owner.Tag) ?? (owner.Level == _fallbackLevel ? HoldingMost(owner) : null) ?? FolderNameOf(_names[owner.Tag]);

	private string? HoldingMost(Owner owner) =>
		_held.GetValueOrDefault(owner) is { Count: > 0 } held
			? held.OrderByDescending(count => count.Value).ThenBy(count => count.Key, StringComparer.Ordinal).First().Key
			: null;

	private string? Matched(int tag)
	{
		if (!_matched.TryGetValue(tag, out string? name))
		{
			var ranks = _ranks[tag];
			name = _matched[tag] = _named.GetValueOrDefault(tag) is { Count: > 0 } named
				? LibraryFolders.NameOf(named
					.OrderByDescending(count => count.Value)
					.ThenBy(count => ranks[MatchKeyOf(LibraryFolders.NameOf(count.Key))])
					.ThenBy(count => count.Key, StringComparer.Ordinal)
					.First().Key)
				: null;
		}

		return name;
	}

	private string Free(string named, int level)
	{
		string category = FolderNameOf(_categories[level]);
		string free = named;
		for (int tried = 1; !CanHold(free); tried++)
		{
			free = tried == 1 ? $"{named} ({category})" : $"{named} ({category} {tried})";
		}

		return free;
	}

	[GeneratedRegex(@"_\([^)]*\)$")]
	private static partial Regex Qualifier();

	private readonly record struct Owner(int Tag, int Level, int? Within);
}
