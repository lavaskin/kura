using Kura.Http;
using Kura.Libraries;
using Kura.Models;
using Microsoft.EntityFrameworkCore;

namespace Kura.Folders;

public sealed class TidyService(LibraryService libraries)
{
	private const int MostListed = 5;

	public async Task<TidyResponse> GetAsync(string libraryId, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		var inputs = await TidyInputs.LoadAsync(db, cancellation);
		var moves = inputs.Places is { } places ? TidyPlan.Moves(places, inputs.Archived) : [];
		var plan = new TidyPlanResponse(
			moves.Count,
			moves.Select(move => move.To).Distinct(StringComparer.Ordinal).Count(),
			TidyPlan.NewFolders(moves, folder => Directory.Exists(library.PathOf(folder))),
			TidyPlan.LeftEmpty(moves, folder => EntriesOf(library, folder), inputs.GivesInbox),
			Most(moves.GroupBy(move => move.To, StringComparer.Ordinal)),
			Most(moves.GroupBy(move => LibraryFolders.FolderOf(move.From), StringComparer.Ordinal)));
		var lastAt = await db.Settings.Select(s => s.LastTidyAt).SingleAsync(cancellation);
		var last = lastAt is { } at ? new LastTidyResponse(DateTime.SpecifyKind(at, DateTimeKind.Utc), await db.TidyMoves.CountAsync(cancellation)) : null;
		var unmoved = library.Unmoved.List();
		var ids = unmoved.Select(file => file.FileId).ToList();
		var still = await db.Files
			.Where(f => ids.Contains(f.FileId) && !f.Missing)
			.ToDictionaryAsync(f => f.FileId, f => f.Path, cancellation);
		return new TidyResponse(
			inputs.Levels,
			plan,
			last,
			[
				.. unmoved
					.Where(file => still.GetValueOrDefault(file.FileId) == file.Path)
					.Select(file => new UnmovedFileResponse(file.FileId, file.Path, file.To, file.Problem.Reason())),
			]);
	}

	public async Task TidyAsync(string libraryId, CancellationToken cancellation)
	{
		const string Refusal = "Couldn't tidy the library";
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		if (!await db.Categories.AnyAsync(c => c.FolderLevel != null, cancellation))
		{
			throw RefusedException.Conflict(
				$"{Refusal}: it has no folder levels, so its images have no folders to go in. Import from folders, in its settings, to choose them.");
		}

		if (!library.Tidy())
		{
			throw Busy(Refusal);
		}
	}

	public async Task UndoAsync(string libraryId, CancellationToken cancellation)
	{
		const string Refusal = "Couldn't undo the last Tidy";
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		if (await db.Settings.Select(s => s.LastTidyAt).SingleAsync(cancellation) is null)
		{
			throw RefusedException.NotFound($"{Refusal}: this library hasn't been tidied since kura last put its files back.");
		}

		if (!library.UndoTidy())
		{
			throw Busy(Refusal);
		}
	}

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
}
