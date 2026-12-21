using Kura.Data;

namespace Kura.Folders;

public sealed record PlannedFolder(string Path, IReadOnlySet<int> Tags, RatingSet Ratings, bool Inbox);

public sealed record ImageGives(IReadOnlySet<int> Tags, RatingSet Ratings, bool Sorted);

public sealed class ImportPlan
{
	private readonly Dictionary<string, PlannedFolder> _folders;

	public ImportPlan(IEnumerable<PlannedFolder> folders)
	{
		_folders = folders.ToDictionary(f => f.Path, StringComparer.Ordinal);
		Tags = _folders.Values.SelectMany(f => f.Tags).ToHashSet();
	}

	public IReadOnlySet<int> Tags { get; }

	public static ImportPlan Of(IEnumerable<ReviewedFolder> folders, Func<PlannedTag, int?> tagIdOf) =>
		new(folders.Select(f => new PlannedFolder(
			f.Path,
			f.Gives.Tags.Select(tagIdOf).Where(id => id is not null).Select(id => id!.Value).ToHashSet(),
			f.Gives.Ratings,
			f.Gives.Inbox)));

	public ImportPlan Keeping(IReadOnlySet<int> tags) =>
		new(_folders.Values.Select(f => f with { Tags = f.Tags.Where(tags.Contains).ToHashSet() }));

	public ImageGives For(string folder)
	{
		var tags = new HashSet<int>();
		var ratings = RatingSet.None;
		bool inbox = false;
		foreach (string link in LibraryFolders.Chain(folder))
		{
			if (!_folders.TryGetValue(link, out var planned))
			{
				continue;
			}

			tags.UnionWith(planned.Tags);
			ratings = planned.Ratings == RatingSet.None ? ratings : planned.Ratings;
			inbox |= planned.Inbox && (link != LibraryFolders.Root || folder == LibraryFolders.Root);
		}

		bool meant = _folders.TryGetValue(folder, out var own) && (own.Tags.Count > 0 || own.Ratings != RatingSet.None);
		return new ImageGives(tags, ratings, !inbox && meant && tags.Count > 0);
	}

	public ImageGives ForFiles(IEnumerable<string> filePaths)
	{
		var tags = new HashSet<int>();
		var ratings = RatingSet.None;
		bool sorted = false;
		foreach (string folder in filePaths.Select(LibraryFolders.FolderOf).Distinct(StringComparer.Ordinal))
		{
			var gives = For(folder);
			tags.UnionWith(gives.Tags);
			ratings |= gives.Ratings;
			sorted |= gives.Sorted;
		}

		return new ImageGives(tags, ratings, sorted);
	}
}
