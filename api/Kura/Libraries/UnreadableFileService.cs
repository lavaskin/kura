using Kura.Data;
using Kura.Http;
using Kura.Indexing;
using Kura.Models;
using Microsoft.EntityFrameworkCore;

namespace Kura.Libraries;

public sealed class UnreadableFileService(LibraryService libraries, LibraryTrash trash)
{
	public async Task<IReadOnlyList<UnreadableFileResponse>> ListAsync(string libraryId, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		var files = await Unreadable(db)
			.OrderBy(f => f.Ignored)
			.ThenBy(f => f.Path)
			.Select(f => new { f.FileId, f.Path, Problem = f.Problem!.Value, f.Size, f.DateModified, f.Ignored })
			.ToListAsync(cancellation);
		return [.. files.Select(f => new UnreadableFileResponse(
			f.FileId,
			f.Path,
			f.Problem.Reason(),
			f.Size,
			DateTime.SpecifyKind(f.DateModified, DateTimeKind.Utc),
			f.Ignored,
			!f.Problem.IsInFile()))];
	}

	public async Task ChangeAsync(string libraryId, ChangeUnreadableFilesRequest request, CancellationToken cancellation)
	{
		var ids = Chosen(request.Ids, request.Ignored == false ? "Couldn't stop ignoring the files" : "Couldn't ignore the files");
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		if (request.Ignored is not { } ignored)
		{
			return;
		}

		await using var db = library.OpenDb();
		await Unreadable(db)
			.Where(f => ids.Contains(f.FileId))
			.ExecuteUpdateAsync(set => set.SetProperty(f => f.Ignored, ignored), cancellation);
		await library.RefreshAsync(db, cancellation);
	}

	public async Task DeleteAsync(string libraryId, DeleteUnreadableFilesRequest request, CancellationToken cancellation)
	{
		var ids = Chosen(request.Ids, "Couldn't delete the files");
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		var files = await Unreadable(db)
			.Where(f => ids.Contains(f.FileId))
			.OrderBy(f => f.Path)
			.Select(f => new { f.FileId, f.Path })
			.ToListAsync(cancellation);

		var problems = new List<TrashProblem>();
		var trashed = new List<int>();
		foreach (var file in files)
		{
			if (trash.TrySend(library, file.Path, problems))
			{
				trashed.Add(file.FileId);
			}
		}

		await Unreadable(db)
			.Where(f => trashed.Contains(f.FileId))
			.ExecuteDeleteAsync(CancellationToken.None);
		await library.RefreshAsync(db, CancellationToken.None);
		if (problems.Count > 0)
		{
			throw LibraryTrash.CouldntDelete("file", problems.Count, files.Count, problems);
		}
	}

	public async Task RetryAsync(string libraryId, RetryUnreadableFilesRequest request, CancellationToken cancellation)
	{
		var ids = Chosen(request.Ids, "Couldn't try the files again");
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		var files = await Unreadable(db)
			.Where(f => ids.Contains(f.FileId))
			.Select(f => new { f.Path, Problem = f.Problem!.Value })
			.ToListAsync(cancellation);
		List<string> again = [.. files.Where(f => !f.Problem.IsInFile()).Select(f => f.Path)];
		if (again.Count > 0)
		{
			library.ReadAgain(again);
		}
	}

	private static IQueryable<LibraryFile> Unreadable(LibraryDb db) => db.Files.Where(f => f.Problem != null);

	private static List<int> Chosen(IReadOnlyList<int>? ids, string couldnt) =>
		ids is { Count: > 0 } ? [.. ids.Distinct()] : throw RefusedException.BadRequest($"{couldnt}: choose some first.");
}
