using System.Text.RegularExpressions;
using Kura.Data;
using Kura.Tags;

namespace Kura.Folders;

public sealed record PlannedTag(int? Id, string Name, int CategoryId);

public sealed record FolderGives(IReadOnlyList<PlannedTag> Tags, RatingSet Ratings, bool Inbox)
{
	public static readonly FolderGives Nothing = new([], RatingSet.None, false);
}

public sealed record ChosenGives(IReadOnlyList<TypedTag> Tags, RatingSet Ratings, bool Inbox);

public sealed record NameDecision(bool Same, ChosenGives? Gives);

public sealed record ImportChoices(
	IReadOnlyList<int> Levels,
	bool Nested,
	IReadOnlyDictionary<string, NameDecision> Names,
	IReadOnlyDictionary<string, ChosenGives> Corrections);

public enum FolderOrigin
{
	Suggested,
	Name,
	Corrected,
	InInbox,
	Undecided,
	InUndecided,
	Unsorted,
}

public sealed record ReviewedFolder(string Path, FolderGives Gives, FolderOrigin Origin)
{
	public FolderGives? Suggested { get; init; }
}

public sealed record RepeatedName(string Key, string Name, int Folders, bool Same, bool Decided, FolderGives Gives, FolderGives Suggested);

public sealed record Review(IReadOnlyList<RepeatedName> Names, IReadOnlyList<ReviewedFolder> Folders);

public sealed partial class FolderReviewer(int defaultCategory, Func<string, PlannedTag?> existing, Func<string, bool> canBeTag)
{
	private const int SameFromFolders = 4;

	private static readonly string[] Joiners = ["_&_", "_and_", "_+_", ",_", "&", "+", ",", "_"];

	public static string KeyOf(string name) => TagNames.Normalise(name);

	public Review Review(IReadOnlyCollection<string> folders, ImportChoices choices)
	{
		var names = Repeated(folders, choices);
		var byKey = names.ToDictionary(n => n.Key, StringComparer.Ordinal);
		var children = folders
			.Where(folder => folder != LibraryFolders.Root)
			.GroupBy(folder => LibraryFolders.ParentOf(folder)!, StringComparer.Ordinal)
			.ToDictionary(
				group => group.Key,
				group => group
					.GroupBy(folder => KeyOf(LibraryFolders.NameOf(folder)), StringComparer.Ordinal)
					.ToDictionary(alike => alike.Key, alike => alike.First(), StringComparer.Ordinal),
				StringComparer.Ordinal);
		var reviewed = new Dictionary<string, ReviewedFolder>(StringComparer.Ordinal);
		foreach (var depth in folders.GroupBy(LibraryFolders.DepthOf).OrderBy(group => group.Key))
		{
			foreach (string folder in depth)
			{
				Visit(folder);
			}
		}

		return OneCategoryEach(new Review(names, [.. folders.Select(folder => reviewed[folder])]));

		void Visit(string folder)
		{
			if (reviewed.ContainsKey(folder))
			{
				return;
			}

			var parts = Joined(folder, children);
			foreach (string part in parts ?? [])
			{
				Visit(part);
			}

			reviewed[folder] = ReviewFolder(folder, choices, byKey, reviewed, parts);
		}
	}

	private ReviewedFolder ReviewFolder(
		string folder,
		ImportChoices choices,
		Dictionary<string, RepeatedName> byKey,
		Dictionary<string, ReviewedFolder> reviewed,
		IReadOnlyList<string>? parts)
	{
		if (folder == LibraryFolders.Root)
		{
			return choices.Corrections.TryGetValue(folder, out var own)
				? new ReviewedFolder(folder, Resolved(own, defaultCategory), FolderOrigin.Corrected)
				: new ReviewedFolder(folder, FolderGives.Nothing with { Inbox = true }, FolderOrigin.Suggested);
		}

		var levels = choices.Levels;
		string parent = LibraryFolders.ParentOf(folder)!;
		int depth = LibraryFolders.DepthOf(folder);
		bool levelled = depth <= levels.Count
			&& (depth == 1 || !choices.Nested || Suggestion(parent).Tags.Any(tag => tag.CategoryId == levels[depth - 2]));
		int category = levelled ? levels[depth - 1] : defaultCategory;
		if (choices.Corrections.TryGetValue(folder, out var corrected))
		{
			return new ReviewedFolder(folder, Resolved(corrected, category), FolderOrigin.Corrected);
		}

		var repeated = byKey.GetValueOrDefault(KeyOf(LibraryFolders.NameOf(folder)));
		bool inInbox = LibraryFolders.Chain(parent).Skip(1).Any(above => Gives(above).Inbox);
		if (repeated is { Same: true })
		{
			return repeated.Decided ? new ReviewedFolder(folder, repeated.Gives, FolderOrigin.Name)
				: new ReviewedFolder(folder, FolderGives.Nothing, inInbox ? FolderOrigin.InInbox : FolderOrigin.Undecided) { Suggested = repeated.Suggested };
		}

		if (inInbox)
		{
			return new ReviewedFolder(folder, FolderGives.Nothing, FolderOrigin.InInbox);
		}

		if (LibraryFolders.Chain(parent).Skip(1).Any(above => reviewed.GetValueOrDefault(above)?.Origin is FolderOrigin.Undecided or FolderOrigin.InUndecided))
		{
			return new ReviewedFolder(folder, FolderGives.Nothing, FolderOrigin.InUndecided);
		}

		if (folder == Places.Unsorted)
		{
			return new ReviewedFolder(folder, FolderGives.Nothing, FolderOrigin.Unsorted);
		}

		if (parts is not null)
		{
			var tags = parts.SelectMany(part => Gives(part).Tags).DistinctBy(tag => tag.Name).ToList();
			return new ReviewedFolder(folder, FolderGives.Nothing with { Tags = tags }, FolderOrigin.Suggested);
		}

		var suggested = TagFrom(LibraryFolders.NameOf(folder), category);
		if (suggested is { Id: null } && repeated is { Same: false } && parent != LibraryFolders.Root)
		{
			string qualified = $"{suggested.Name}_({Qualifier()})";
			suggested = existing(qualified) ?? (canBeTag(qualified) ? suggested with { Name = qualified } : suggested);
		}

		return new ReviewedFolder(folder, FolderGives.Nothing with { Tags = suggested is null ? [] : [suggested] }, FolderOrigin.Suggested);

		FolderGives Gives(string other) => reviewed.TryGetValue(other, out var done) ? done.Gives : FolderGives.Nothing;

		FolderGives Suggestion(string other) => reviewed.TryGetValue(other, out var done) ? done.Suggested ?? done.Gives : FolderGives.Nothing;

		string Qualifier()
		{
			var tags = Suggestion(parent).Tags;
			var above = depth - 2 < levels.Count ? tags.FirstOrDefault(tag => tag.CategoryId == levels[depth - 2]) : null;
			return (above ?? tags.FirstOrDefault())?.Name ?? Cleaned(LibraryFolders.NameOf(parent));
		}
	}

	private List<RepeatedName> Repeated(IReadOnlyCollection<string> folders, ImportChoices choices)
	{
		var levels = choices.Levels;
		return
		[
			.. folders
				.Where(folder => folder != LibraryFolders.Root)
				.GroupBy(folder => KeyOf(LibraryFolders.NameOf(folder)), StringComparer.Ordinal)
				.Where(group => group.Count() > 1 || choices.Names.GetValueOrDefault(group.Key) is { Same: true, Gives: not null })
				.Select(group =>
				{
					var depths = group.Select(LibraryFolders.DepthOf).ToList();
					bool different = choices.Nested
						&& depths.Distinct().Count() == 1
						&& depths[0] >= 2
						&& depths[0] <= levels.Count
						&& group.Count() < SameFromFolders;
					int usual = depths.GroupBy(depth => depth).OrderByDescending(same => same.Count()).ThenBy(same => same.Key).First().Key;
					int category = usual <= levels.Count ? levels[usual - 1] : defaultCategory;
					string name = LibraryFolders.NameOf(group.First());
					var decided = choices.Names.GetValueOrDefault(group.Key);
					bool same = decided?.Same ?? !different;
					var suggested = TagFrom(name, category) is { } tag ? FolderGives.Nothing with { Tags = [tag] } : FolderGives.Nothing;
					var gives = same && decided?.Gives is { } chosen ? Resolved(chosen, category) : FolderGives.Nothing;
					return new RepeatedName(group.Key, name, group.Count(), same, decided is not null && (!same || decided.Gives is not null), gives, suggested);
				})
				.OrderBy(name => name.Key, StringComparer.Ordinal),
		];
	}

	private FolderGives Resolved(ChosenGives chosen, int category) => new(
		[.. chosen.Tags.Select(tag => existing(tag.Name) ?? new PlannedTag(null, tag.Name, tag.CategoryId ?? category)).DistinctBy(tag => tag.Name)],
		chosen.Ratings,
		chosen.Inbox);

	private static Review OneCategoryEach(Review review)
	{
		var categories = new Dictionary<string, int>(StringComparer.Ordinal);
		var chosen = review.Folders.Where(folder => folder.Origin == FolderOrigin.Corrected).Select(folder => folder.Gives)
			.Concat(review.Names.Where(name => name.Decided).Select(name => name.Gives));
		foreach (var tag in chosen.SelectMany(gives => gives.Tags).Where(tag => tag.Id is null))
		{
			categories.TryAdd(tag.Name, tag.CategoryId);
		}

		var folders = review.Folders.Select(folder => folder with { Gives = OneEach(folder.Gives) }).ToList();
		return new Review([.. review.Names.Select(name => name with { Gives = OneEach(name.Gives), Suggested = OneEach(name.Suggested) })], folders);

		FolderGives OneEach(FolderGives gives) => gives with
		{
			Tags = [.. gives.Tags.Select(tag => tag.Id is not null || categories.TryAdd(tag.Name, tag.CategoryId) ? tag : tag with { CategoryId = categories[tag.Name] })],
		};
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
