using Kura.Data;

namespace Kura.Folders;

public sealed record PlannedFolder(string Path, IReadOnlySet<int> Tags, RatingSet Ratings, bool Inbox);

public sealed record FolderGives(IReadOnlySet<int> Tags, RatingSet Ratings, bool Sorted);

public sealed class ImportPlan
{
	private readonly Dictionary<string, PlannedFolder> _folders;

	public ImportPlan(IEnumerable<PlannedFolder> folders)
	{
		_folders = folders.ToDictionary(f => f.Path, StringComparer.Ordinal);
	}

	public FolderGives For(string folder)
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

		return new FolderGives(tags, ratings, !inbox && tags.Count > 0);
	}

	public FolderGives ForFiles(IEnumerable<string> filePaths)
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

		return new FolderGives(tags, ratings, sorted);
	}
}
