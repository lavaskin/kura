namespace Kura.Folders;

public sealed record PlannedMove(int FileId, int ImageId, string From, string To);

public static class TidyPlan
{
	public static List<PlannedMove> Moves(Places places, IEnumerable<ArchivedImage> images) =>
	[
		.. images.SelectMany(image =>
		{
			string place = places.Of(image);
			return image.Files
				.Where(file => LibraryFolders.FolderOf(file.Path) != place)
				.Select(file => new PlannedMove(file.FileId, image.ImageId, file.Path, place));
		}),
	];

	public static bool Retrying(IReadOnlyCollection<PlannedMove> moves, Unmoved unmoved) =>
		moves.Count > 0 && moves.All(move => unmoved.Has(move.FileId));

	public static List<string> NewFolders(IEnumerable<PlannedMove> moves, Func<string, bool> exists, Func<string, bool> inTheWay) =>
	[
		.. moves
			.Where(move => !LibraryFolders.Chain(move.To).Skip(1).Any(inTheWay))
			.SelectMany(move => LibraryFolders.Chain(move.To).Skip(1))
			.Distinct(StringComparer.Ordinal)
			.Where(folder => !exists(folder))
			.Order(StringComparer.Ordinal),
	];

	public static List<string> InTheWay(IEnumerable<PlannedMove> moves, Func<string, bool> inTheWay) =>
	[
		.. moves
			.Select(move => LibraryFolders.Chain(move.To).Skip(1).FirstOrDefault(inTheWay))
			.OfType<string>()
			.Distinct(StringComparer.Ordinal)
			.Order(StringComparer.Ordinal),
	];

	public static List<string> LeftEmpty(IReadOnlyCollection<PlannedMove> moves, Func<string, IReadOnlyCollection<string>?> entriesOf, Func<string, bool> kept)
	{
		var leaving = moves
			.GroupBy(move => LibraryFolders.FolderOf(move.From), StringComparer.Ordinal)
			.ToDictionary(group => group.Key, group => group.Select(move => LibraryFolders.NameOf(move.From)).ToHashSet(StringComparer.Ordinal), StringComparer.Ordinal);
		var filling = moves.SelectMany(move => LibraryFolders.Chain(move.To)).ToHashSet(StringComparer.Ordinal);
		var removed = new HashSet<string>(StringComparer.Ordinal);
		foreach (string folder in Above(leaving.Keys).Where(folder => !filling.Contains(folder) && !kept(folder)))
		{
			if (entriesOf(folder) is { } entries
				&& entries.All(name => leaving.GetValueOrDefault(folder)?.Contains(name) == true || removed.Contains($"{folder}/{name}")))
			{
				removed.Add(folder);
			}
		}

		return [.. removed.Order(StringComparer.Ordinal)];
	}

	public static IEnumerable<string> Above(IEnumerable<string> folders) =>
		folders
			.SelectMany(folder => LibraryFolders.Chain(folder).Skip(1))
			.Distinct(StringComparer.Ordinal)
			.OrderByDescending(LibraryFolders.DepthOf)
			.ThenBy(folder => folder, StringComparer.Ordinal);
}
