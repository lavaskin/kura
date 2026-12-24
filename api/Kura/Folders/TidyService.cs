using Kura.Data;
using Kura.Http;
using Kura.Libraries;
using Kura.Models;
using Kura.Tags;
using Microsoft.EntityFrameworkCore;

namespace Kura.Folders;

public sealed class TidyService(LibraryService libraries, TimeProvider time)
{
	private const int MostListed = 5;

	private static readonly TidyPlanResponse NoPlaces = new(0, 0, [], [], [], [], [], [], false, false);

	public async Task<TidyResponse> GetAsync(string libraryId, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await library.ForgetUnmovedGoneAsync(db, cancellation);
		var places = await Places.LoadAsync(db, cancellation);
		var plan = places is null ? NoPlaces : await PlanAsync(library, db, places, cancellation);
		var lastAt = await db.Settings.Select(s => s.LastTidyAt).SingleAsync(cancellation);
		int lastMoved = await db.TidyMoves.CountAsync(cancellation);
		var last = lastAt is { } at && lastMoved > 0 ? new LastTidyResponse(DateTime.SpecifyKind(at, DateTimeKind.Utc), lastMoved) : null;
		return new TidyResponse(
			plan,
			last,
			[.. library.Unmoved.List().Select(file => new UnmovedFileResponse(file.FileId, file.Path, file.To, file.Problem.Reason()))]);
	}

	public async Task TidyAsync(string libraryId, CancellationToken cancellation)
	{
		const string Refusal = "Couldn't tidy the library";
		var library = await libraries.FindOpenAsync(libraryId, cancellation, Refusal);
		await using var db = library.OpenDb();
		if (library.Importing)
		{
			throw Importing(Refusal);
		}

		if (await db.Settings.Select(s => s.LastImportAt).SingleAsync(cancellation) is null)
		{
			throw RefusedException.Conflict(
				$"{Refusal}: its folders haven't been imported yet, so kura doesn't know which are its inbox. Import from folders, in its settings, first.");
		}

		if (!await db.Categories.AnyAsync(c => c.FolderLevel != null, cancellation))
		{
			throw RefusedException.Conflict(
				$"{Refusal}: it has no folder levels, so its images have no places to go in. Choose them in Folder levels, in its settings.");
		}

		var started = await libraries.StartTidyAsync(library, undo: false, Refusal, cancellation);
		if (started == TidyStart.Importing)
		{
			throw Importing(Refusal);
		}

		if (started == TidyStart.Busy)
		{
			throw Busy(Refusal);
		}
	}

	public async Task UndoAsync(string libraryId, CancellationToken cancellation)
	{
		const string Refusal = "Couldn't undo the last Tidy";
		var library = await libraries.FindOpenAsync(libraryId, cancellation, Refusal);
		await using var db = library.OpenDb();
		if (!await db.TidyMoves.AnyAsync(cancellation))
		{
			throw RefusedException.NotFound($"{Refusal}: there's nothing to put back.");
		}

		if (library.Importing)
		{
			throw Importing(Refusal);
		}

		var started = await libraries.StartTidyAsync(library, undo: true, Refusal, cancellation);
		if (started == TidyStart.Importing)
		{
			throw Importing(Refusal);
		}

		if (started == TidyStart.Busy)
		{
			throw Busy(Refusal);
		}
	}

	public static RefusedException Tidying(string refusal) =>
		RefusedException.Conflict($"{refusal}: kura is tidying the library, or putting its files back. Try again once that's done.");

	private static RefusedException Importing(string refusal) =>
		RefusedException.Conflict($"{refusal}: kura is importing its folders. Try again once that's done.");

	private static RefusedException Busy(string refusal) =>
		RefusedException.Conflict($"{refusal}: kura is tidying it, or putting its files back, already.");

	private static IReadOnlyCollection<string>? EntriesOf(Library library, string folder)
	{
		var info = new DirectoryInfo(library.PathOf(folder));
		return info.Exists && info.LinkTarget is null ? [.. info.EnumerateFileSystemInfos().Select(entry => entry.Name)] : null;
	}

	private static List<TidyFolderResponse> Most(IEnumerable<IGrouping<string, PlannedMove>> folders) =>
	[
		.. folders
			.Select(folder => new TidyFolderResponse(folder.Key, folder.Count()))
			.OrderByDescending(folder => folder.Files)
			.ThenBy(folder => folder.Path, StringComparer.Ordinal)
			.Take(MostListed),
	];

	private static bool Within(string folder, string root) => folder == root || folder.StartsWith($"{root}/", StringComparison.Ordinal);

	private async Task<TidyPlanResponse> PlanAsync(Library library, LibraryDb db, Places places, CancellationToken cancellation)
	{
		var moves = places.Moves();
		return new TidyPlanResponse(
			moves.Count,
			moves.Select(move => move.To).Distinct(StringComparer.Ordinal).Count(),
			await RenamesAsync(db, places.Renames(), moves, cancellation),
			TidyPlan.NewFolders(moves, folder => Directory.Exists(library.PathOf(folder)), InTheWay),
			TidyPlan.InTheWay(moves, InTheWay),
			TidyPlan.LeftEmpty(moves, folder => EntriesOf(library, folder), places.Imported.GivesInbox),
			Most(moves.GroupBy(move => move.To, StringComparer.Ordinal)),
			Most(moves.GroupBy(move => LibraryFolders.FolderOf(move.From), StringComparer.Ordinal)),
			library.Unmoved.OnlyRetries(moves),
			TidyPlan.FlattensRatings(moves, places.Imported.RatesByName));

		bool InTheWay(string folder) => FolderChain.InTheWay(new DirectoryInfo(library.PathOf(folder)));
	}

	private async Task<List<TidyRenameResponse>> RenamesAsync(
		LibraryDb db,
		IReadOnlyList<FolderRename> renames,
		IReadOnlyList<PlannedMove> moves,
		CancellationToken cancellation)
	{
		var tags = new LibraryTags(db, time);
		var listed = new List<TidyRenameResponse>();
		foreach (var rename in renames)
		{
			int files = moves.Count(move => Within(LibraryFolders.FolderOf(move.From), rename.From) && Within(move.To, rename.To));
			if (files == 0)
			{
				continue;
			}

			string alias = TagNames.Normalise(LibraryFolders.NameOf(rename.From));
			string? cantKeep = await tags.WhyNotAliasAsync(rename.TagId, alias, cancellation) is { } why ? $"Can't be kept: {why}" : null;
			listed.Add(new TidyRenameResponse(rename.TagId, rename.From, rename.To, files, alias, cantKeep));
		}

		return [.. listed.OrderByDescending(rename => rename.Files).ThenBy(rename => rename.From, StringComparer.Ordinal)];
	}
}
