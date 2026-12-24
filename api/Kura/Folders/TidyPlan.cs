namespace Kura.Folders;

public sealed record PlannedMove(int FileId, int ImageId, string From, string To);

public static class TidyPlan
{
	public static List<string> NewFolders(IEnumerable<PlannedMove> moves, Func<string, bool> exists, Func<string, bool> inTheWay) =>
	[
		.. moves
			.Where(move => !Blocked(move, inTheWay))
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

	public static List<string> LeftEmpty(
		IReadOnlyCollection<PlannedMove> moves,
		Func<string, IReadOnlyCollection<string>?> entriesOf,
		Func<string, bool> kept,
		Func<string, bool> inTheWay)
	{
		var unblocked = moves.Where(move => !Blocked(move, inTheWay)).ToList();
		var leaving = unblocked
			.GroupBy(move => LibraryFolders.FolderOf(move.From), StringComparer.Ordinal)
			.ToDictionary(group => group.Key, group => group.Select(move => LibraryFolders.NameOf(move.From)).ToHashSet(StringComparer.Ordinal), StringComparer.Ordinal);
		var filling = unblocked.SelectMany(move => LibraryFolders.Chain(move.To)).ToHashSet(StringComparer.Ordinal);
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

	private static bool Blocked(PlannedMove move, Func<string, bool> inTheWay) =>
		LibraryFolders.Chain(move.To).Skip(1).Any(inTheWay);

	public static bool FlattensRatings(IEnumerable<PlannedMove> moves, Func<string, bool> rates) =>
		moves.Any(move => LibraryFolders.Chain(LibraryFolders.FolderOf(move.From))
			.Skip(1)
			.Any(folder => rates(folder) && !FolderPaths.IsWithin(move.To, folder)));

	public static IEnumerable<string> Above(IEnumerable<string> folders) =>
		folders
			.SelectMany(folder => LibraryFolders.Chain(folder).Skip(1))
			.Distinct(StringComparer.Ordinal)
			.OrderByDescending(LibraryFolders.DepthOf)
			.ThenBy(folder => folder, StringComparer.Ordinal);
}
