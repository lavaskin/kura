using System.Text.RegularExpressions;
using Kura.Data;
using Kura.Tags;

namespace Kura.Folders;

public sealed record PlannedTag(int? Id, string Name, int CategoryId);

public sealed record FolderChoice(IReadOnlyList<PlannedTag> Tags, RatingSet Ratings, bool Inbox)
{
	public static readonly FolderChoice Nothing = new([], RatingSet.None, false);
}

public sealed record NameDecision(bool Same, FolderChoice? Gives);

public sealed record ImportChoices(
	IReadOnlyList<int> Levels,
	bool Nested,
	IReadOnlyDictionary<string, NameDecision> Names,
	IReadOnlyDictionary<string, FolderChoice> Corrections);

public enum FolderOrigin
{
	Suggested,
	Name,
	Corrected,
	InInbox,
}

public sealed record ReviewedFolder(string Path, FolderChoice Gives, FolderOrigin Origin);

public sealed record RepeatedName(string Key, string Name, int Folders, bool Same, FolderChoice Gives);

public sealed record Review(IReadOnlyList<RepeatedName> Names, IReadOnlyList<ReviewedFolder> Folders);

public sealed partial class ImportPlanner(int defaultCategory, Func<string, PlannedTag?> existing, Func<string, bool> canBeTag)
{
	private const int SameFromFolders = 4;

	private static readonly string[] Joiners = ["_&_", "_and_", "_+_", ",_", "&", "+", ",", "_"];

	public static string KeyOf(string name) => TagNames.Normalise(name);

	public Review Plan(IReadOnlyCollection<string> folders, ImportChoices choices)
	{
		var levels = choices.Levels;
		var names = Repeated(folders, choices);
		var byKey = names.ToDictionary(n => n.Key, StringComparer.Ordinal);
		var children = folders
			.Where(folder => folder != LibraryFolders.Root)
			.GroupBy(folder => LibraryFolders.ParentOf(folder)!, StringComparer.Ordinal)
			.ToDictionary(
				group => group.Key,
				group => group.ToDictionary(folder => KeyOf(LibraryFolders.NameOf(folder)), folder => folder, StringComparer.Ordinal),
				StringComparer.Ordinal);
		var reviewed = new Dictionary<string, ReviewedFolder>(StringComparer.Ordinal);
		foreach (var depth in folders.GroupBy(LibraryFolders.DepthOf).OrderBy(group => group.Key))
		{
			var joined = depth.ToDictionary(folder => folder, folder => Joined(folder, children), StringComparer.Ordinal);
			foreach (string folder in depth.OrderBy(folder => joined[folder] is null ? 0 : 1))
			{
				reviewed[folder] = ReviewFolder(folder, choices, byKey, reviewed, joined[folder]);
			}
		}

		return new Review(names, [.. folders.Select(folder => reviewed[folder])]);
	}

	private ReviewedFolder ReviewFolder(
		string folder,
		ImportChoices choices,
		Dictionary<string, RepeatedName> byKey,
		Dictionary<string, ReviewedFolder> reviewed,
		IReadOnlyList<string>? parts)
	{
		if (choices.Corrections.TryGetValue(folder, out var corrected))
		{
			return new ReviewedFolder(folder, corrected, FolderOrigin.Corrected);
		}

		if (folder == LibraryFolders.Root)
		{
			return new ReviewedFolder(folder, FolderChoice.Nothing with { Inbox = true }, FolderOrigin.Suggested);
		}

		var repeated = byKey.GetValueOrDefault(KeyOf(LibraryFolders.NameOf(folder)));
		if (repeated is { Same: true })
		{
			return new ReviewedFolder(folder, repeated.Gives, FolderOrigin.Name);
		}

		string parent = LibraryFolders.ParentOf(folder)!;
		if (LibraryFolders.Chain(parent).Skip(1).Any(above => Gives(above).Inbox))
		{
			return new ReviewedFolder(folder, FolderChoice.Nothing, FolderOrigin.InInbox);
		}

		if (parts is not null)
		{
			var tags = parts.SelectMany(part => Gives(part).Tags).DistinctBy(tag => tag.Name).ToList();
			return new ReviewedFolder(folder, FolderChoice.Nothing with { Tags = tags }, FolderOrigin.Suggested);
		}

		var levels = choices.Levels;
		int depth = LibraryFolders.DepthOf(folder);
		bool levelled = depth <= levels.Count
			&& (depth == 1 || !choices.Nested || Gives(parent).Tags.Any(tag => tag.CategoryId == levels[depth - 2]));
		var suggested = TagFrom(LibraryFolders.NameOf(folder), levelled ? levels[depth - 1] : defaultCategory);
		if (suggested is { Id: null } && repeated is { Same: false } && depth > 1)
		{
			string qualified = $"{suggested.Name}_({Cleaned(LibraryFolders.NameOf(parent))})";
			suggested = existing(qualified) ?? (canBeTag(qualified) ? suggested with { Name = qualified } : suggested);
		}

		return new ReviewedFolder(folder, FolderChoice.Nothing with { Tags = suggested is null ? [] : [suggested] }, FolderOrigin.Suggested);

		FolderChoice Gives(string other) => reviewed.TryGetValue(other, out var done) ? done.Gives : FolderChoice.Nothing;
	}

	private List<RepeatedName> Repeated(IReadOnlyCollection<string> folders, ImportChoices choices)
	{
		var levels = choices.Levels;
		return
		[
			.. folders
				.Where(folder => folder != LibraryFolders.Root)
				.GroupBy(folder => KeyOf(LibraryFolders.NameOf(folder)), StringComparer.Ordinal)
				.Where(group => group.Count() > 1)
				.Select(group =>
				{
					var depths = group.Select(LibraryFolders.DepthOf).Distinct().ToList();
					bool different = choices.Nested && depths is [var depth] && depth >= 2 && depth <= levels.Count && group.Count() < SameFromFolders;
					var decided = choices.Names.GetValueOrDefault(group.Key);
					var tag = TagFrom(LibraryFolders.NameOf(group.First()), depths is [var only] && only <= levels.Count ? levels[only - 1] : defaultCategory);
					return new RepeatedName(
						group.Key,
						LibraryFolders.NameOf(group.First()),
						group.Count(),
						decided?.Same ?? !different,
						decided?.Gives ?? FolderChoice.Nothing with { Tags = tag is null ? [] : [tag] });
				})
				.OrderBy(name => name.Key, StringComparer.Ordinal),
		];
	}

	private PlannedTag? TagFrom(string folderName, int categoryId)
	{
		string name = Cleaned(folderName);
		return name.Length == 0 || DateOrNumber().IsMatch(name) ? null
			: existing(name) ?? (canBeTag(name) ? new PlannedTag(null, name, categoryId) : null);
	}

	private static string Cleaned(string folderName) => TagNames.Normalise(folderName).Trim('_');

	private static IReadOnlyList<string>? Joined(string folder, Dictionary<string, Dictionary<string, string>> children)
	{
		if (folder == LibraryFolders.Root)
		{
			return null;
		}

		string name = KeyOf(LibraryFolders.NameOf(folder));
		var siblings = children[LibraryFolders.ParentOf(folder)!];
		var found = new List<string>?[name.Length + 1];
		found[0] = [];
		for (int start = 0; start < name.Length; start++)
		{
			if (found[start] is not { } before)
			{
				continue;
			}

			foreach (var (sibling, path) in siblings)
			{
				if (sibling == name || !name.AsSpan(start).StartsWith(sibling, StringComparison.Ordinal))
				{
					continue;
				}

				int end = start + sibling.Length;
				if (end == name.Length)
				{
					found[end] ??= [.. before, path];
					continue;
				}

				foreach (string joiner in Joiners.Where(joiner => name.AsSpan(end).StartsWith(joiner, StringComparison.Ordinal)))
				{
					found[end + joiner.Length] ??= [.. before, path];
				}
			}
		}

		return found[name.Length] is { Count: >= 2 } parts ? parts : null;
	}

	[GeneratedRegex(@"^[0-9][0-9_.\-]*$")]
	private static partial Regex DateOrNumber();
}
