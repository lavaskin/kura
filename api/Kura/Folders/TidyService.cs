using Kura.Data;
using Kura.Http;
using Kura.Libraries;
using Kura.Models;
using Kura.Tags;
using Microsoft.EntityFrameworkCore;

namespace Kura.Folders;

public sealed class TidyService(LibraryService libraries)
{
	private const int MostListed = 5;

	public async Task<TidyResponse> GetAsync(string libraryId, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await library.ForgetUnmovedGoneAsync(db, cancellation);
		var inputs = await TidyInputs.LoadAsync(db, cancellation);
		var moves = inputs.Places is { } places ? TidyPlan.Moves(places, inputs.Archived) : [];
		var plan = new TidyPlanResponse(
			moves.Count,
			moves.Select(move => move.To).Distinct(StringComparer.Ordinal).Count(),
			inputs.Places is { } placed ? await RenamesAsync(db, placed.Renames(), moves, cancellation) : [],
			TidyPlan.NewFolders(moves, folder => Directory.Exists(library.PathOf(folder)), InTheWay),
			TidyPlan.InTheWay(moves, InTheWay),
			TidyPlan.LeftEmpty(moves, folder => EntriesOf(library, folder), inputs.GivesInbox),
			Most(moves.GroupBy(move => move.To, StringComparer.Ordinal)),
			Most(moves.GroupBy(move => LibraryFolders.FolderOf(move.From), StringComparer.Ordinal)),
			TidyPlan.Retrying(moves, library.Unmoved));
		var lastAt = await db.Settings.Select(s => s.LastTidyAt).SingleAsync(cancellation);
		int lastMoved = await db.TidyMoves.CountAsync(cancellation);
		var last = lastAt is { } at && lastMoved > 0 ? new LastTidyResponse(DateTime.SpecifyKind(at, DateTimeKind.Utc), lastMoved) : null;
		return new TidyResponse(
			plan,
			last,
			[.. library.Unmoved.List().Select(file => new UnmovedFileResponse(file.FileId, file.Path, file.To, file.Problem.Reason()))]);

		bool InTheWay(string folder) => Tidier.InTheWay(new DirectoryInfo(library.PathOf(folder)));
	}

	public async Task TidyAsync(string libraryId, CancellationToken cancellation)
	{
		const string Refusal = "Couldn't tidy the library";
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		if (library.Status.Importing is not null)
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
				$"{Refusal}: it has no folder levels, so its images have no places to go in. Import from folders, in its settings, to choose them.");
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

		if (library.Status.Importing is not null)
		{
			throw Importing(Refusal);
		}

		if (!library.UndoTidy())
		{
			throw Busy(Refusal);
		}
	}

	private static RefusedException Importing(string refusal) =>
		RefusedException.Conflict($"{refusal}: kura is importing its folders. Try again once that's done.");

	private static RefusedException Busy(string refusal) =>
		RefusedException.Conflict($"{refusal}: kura is tidying it, or putting its files back, already.");

	private static async Task<List<TidyRenameResponse>> RenamesAsync(
		LibraryDb db,
		IReadOnlyList<FolderRename> renames,
		IReadOnlyList<PlannedMove> moves,
		CancellationToken cancellation)
	{
		var aliases = renames.Select(rename => TagNames.Normalise(LibraryFolders.NameOf(rename.From))).Distinct(StringComparer.Ordinal).ToList();
		var ids = renames.Select(rename => rename.TagId).Distinct().ToList();
		var tags = await db.Tags.Where(t => ids.Contains(t.TagId)).ToDictionaryAsync(t => t.TagId, t => t.Name, cancellation);
		var tagsNamed = await db.Tags.Where(t => aliases.Contains(t.Name)).Select(t => t.Name).ToListAsync(cancellation);
		var aliasesNamed = await db.TagAliases
			.Where(a => aliases.Contains(a.Name))
			.ToDictionaryAsync(a => a.Name, a => a.Tag!.Name, cancellation);
		var libraryNames = await TagNames.OfLibraryAsync(db, cancellation);
		return
		[
			.. renames
				.Select(rename =>
				{
					string alias = TagNames.Normalise(LibraryFolders.NameOf(rename.From));
					string? cantKeep = libraryNames.WhyNot(alias) is { } why ? $"Can't be kept: {why}"
						: tagsNamed.Contains(alias) ? $"Can't be kept: there's a tag called {alias} already."
						: aliasesNamed.TryGetValue(alias, out string? other) ? $"Can't be kept: {alias} is an alias of {other} already."
						: null;
					int files = moves.Count(move => Within(LibraryFolders.FolderOf(move.From), rename.From) && Within(move.To, rename.To));
					return new TidyRenameResponse(rename.TagId, tags[rename.TagId], rename.From, rename.To, files, alias, cantKeep);
				})
				.Where(rename => rename.Files > 0)
				.OrderByDescending(rename => rename.Files)
				.ThenBy(rename => rename.From, StringComparer.Ordinal),
		];

		static bool Within(string folder, string root) => folder == root || folder.StartsWith($"{root}/", StringComparison.Ordinal);
	}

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
