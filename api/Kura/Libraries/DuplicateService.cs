using Kura.Data;
using Kura.Folders;
using Kura.Http;
using Kura.Models;
using Kura.Search;
using Microsoft.EntityFrameworkCore;

namespace Kura.Libraries;

public sealed class DuplicateService(LibraryService libraries, LibraryTrash trash)
{
	private const string CouldntKeep = "Couldn't keep the files";
	private const string CouldntKeepAll = "Couldn't keep all the files";

	public async Task<IReadOnlyList<DuplicateResponse>> ListAsync(string libraryId, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		var images = await db.Images
			.Where(ImageFilters.Unresolved)
			.OrderByDescending(i => i.ImageId)
			.Select(ImageQuery.Response)
			.ToListAsync(cancellation);
		if (images.Count == 0)
		{
			return [];
		}

		var ids = images.Select(i => i.Id).ToList();
		var files = (await db.Files
				.Where(f => f.ImageId != null && ids.Contains(f.ImageId.Value) && !f.Missing)
				.Select(f => new { ImageId = f.ImageId!.Value, f.FileId, f.Path, f.DateModified })
				.ToListAsync(cancellation))
			.ToLookup(f => f.ImageId, f => new Copy(f.FileId, f.Path, DateTime.SpecifyKind(f.DateModified, DateTimeKind.Utc)));
		var tags = (await db.ImageTags
				.Where(t => ids.Contains(t.ImageId))
				.Select(t => new { t.ImageId, t.TagId })
				.ToListAsync(cancellation))
			.ToLookup(t => t.ImageId, t => t.TagId);
		var given = await ImportService.GivenNowAsync(library, db, cancellation);
		var places = await Places.LoadAsync(db, cancellation);
		return
		[
			.. images.Select(image =>
			{
				var copies = files[image.Id].ToList();
				var suggested = Suggest(copies, tags[image.Id].ToHashSet(), given, places?.Of(image.Id));
				return new DuplicateResponse(
					image,
					[
						.. copies
							.OrderBy(copy => copy != suggested)
							.ThenBy(copy => copy.Path, StringComparer.Ordinal)
							.Select(copy => new DuplicateFileResponse(copy.FileId, copy.Path, copy.Modified)),
					],
					suggested.FileId);
			}),
		];
	}

	public async Task<KeptFilesResponse> KeepAsync(string libraryId, KeepFilesRequest request, CancellationToken cancellation)
	{
		var ids = ChosenIds.From(request.Files, CouldntKeep);
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		return await library.OneMoveAtATimeAsync(() => KeepAsync(library, ids, cancellation), cancellation);
	}

	public async Task KeepAllAsync(string libraryId, KeepAllFilesRequest request, CancellationToken cancellation)
	{
		var ids = ChosenIds.From(request.Ids, CouldntKeepAll);
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		int kept = await db.Images
			.Where(i => ids.Contains(i.ImageId))
			.ExecuteUpdateAsync(set => set.SetProperty(i => i.FilesKept, i => i.Files.Count(f => !f.Missing)), cancellation);
		if (kept == 0)
		{
			throw RefusedException.NotFound($"{CouldntKeepAll}: none of the images is in this library.");
		}

		await library.RefreshAsync(db, cancellation);
	}

	private static Copy Suggest(IReadOnlyList<Copy> copies, IReadOnlySet<int> tags, ImportPlan given, string? place) => copies
		.OrderByDescending(copy => LibraryFolders.FolderOf(copy.Path) == place)
		.ThenByDescending(copy => Shared(LibraryFolders.FolderOf(copy.Path), place))
		.ThenByDescending(copy => given.For(LibraryFolders.FolderOf(copy.Path)).Tags.Count(tags.Contains))
		.ThenBy(copy => copy.Modified)
		.ThenBy(copy => copy.Path, StringComparer.Ordinal)
		.First();

	private static int Shared(string folder, string? place)
	{
		if (place is null || folder == LibraryFolders.Root)
		{
			return 0;
		}

		string[] along = folder.Split('/');
		string[] toward = place.Split('/');
		int shared = 0;
		while (shared < Math.Min(along.Length, toward.Length) && along[shared] == toward[shared])
		{
			shared++;
		}

		return shared;
	}

	private static string? WhyNotKept(Library library, LibraryFile file)
	{
		var info = new FileInfo(library.PathOf(file.Path));
		return file.Missing || !info.Exists ? "it isn't there any more"
			: info.Length != file.Size || info.LastWriteTimeUtc != file.DateModified ? "it's changed since kura read it"
			: null;
	}

	private static string NotKept(IReadOnlyList<(string Path, string Why)> notKept)
	{
		var (path, why) = notKept[0];
		int others = notKept.Count - 1;
		string which = others switch
		{
			0 => path,
			1 => $"{path} and 1 other file",
			_ => $"{path} and {others} other files",
		};
		string whose = others == 0 ? "its image's" : "their images'";
		return $"Couldn't keep {which}: {why}, so kura left {whose} other files where they are.";
	}

	private async Task<KeptFilesResponse> KeepAsync(Library library, List<int> ids, CancellationToken cancellation)
	{
		await using var db = library.OpenDb();
		var chosen = await db.Files
			.Where(f => ids.Contains(f.FileId) && f.ImageId != null)
			.OrderBy(f => f.Path)
			.ToListAsync(cancellation);
		if (chosen.Count == 0)
		{
			throw RefusedException.NotFound($"{CouldntKeep}: none of them is a file of an image in this library.");
		}

		var imageIds = chosen.Select(f => f.ImageId!.Value).Distinct().ToList();
		var others = (await db.Files
				.Where(f => f.ImageId != null && imageIds.Contains(f.ImageId.Value) && !f.Missing && !ids.Contains(f.FileId))
				.OrderBy(f => f.Path)
				.ToListAsync(cancellation))
			.ToLookup(f => f.ImageId!.Value);
		var notKept = new List<(string Path, string Why)>();
		var problems = new List<TrashProblem>();
		var trashed = new List<int>();
		int sending = 0;
		foreach (var image in chosen.GroupBy(f => f.ImageId!.Value))
		{
			var reasons = image.Select(file => (file.Path, Why: WhyNotKept(library, file))).ToList();
			if (reasons.All(reason => reason.Why is not null))
			{
				notKept.Add((reasons[0].Path, reasons[0].Why!));
				continue;
			}

			foreach (var other in others[image.Key])
			{
				sending++;
				if (trash.Send(library, other.Path) is { } problem)
				{
					problems.Add(problem);
				}
				else
				{
					db.Files.Remove(other);
					trashed.Add(other.FileId);
				}
			}
		}

		await db.SaveChangesAsync(CancellationToken.None);
		await library.RefreshAsync(db, CancellationToken.None);

		var said = new List<string>();
		if (notKept.Count > 0)
		{
			said.Add(NotKept(notKept));
		}

		if (problems.Count > 0)
		{
			said.Add(LibraryTrash.WhyNotDeleted("file", problems.Count, sending, problems));
		}

		string? warning = said.Count > 0 ? string.Join(' ', said) : null;
		return trashed.Count == 0 && warning is not null
			? throw RefusedException.Conflict(warning)
			: new KeptFilesResponse([.. trashed.Order()], warning);
	}

	private sealed record Copy(int FileId, string Path, DateTime Modified);
}
