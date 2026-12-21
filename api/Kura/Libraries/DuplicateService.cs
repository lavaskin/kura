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

	public async Task<DuplicatesResponse> ListAsync(string libraryId, bool safe, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		var listed = db.Images.Where(ImageFilters.DuplicateNotKept);
		bool hiding = safe && await db.RatingsOnAsync(cancellation);
		var images = await (hiding ? listed.Where(ImageFilters.Safe) : listed)
			.OrderByDescending(i => i.ImageId)
			.Select(ImageQuery.Response)
			.ToListAsync(cancellation);
		int hidden = hiding ? await listed.CountAsync(Predicates.Not(ImageFilters.Safe), cancellation) : 0;
		if (images.Count == 0)
		{
			return new DuplicatesResponse([], hidden);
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
		return new DuplicatesResponse(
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
			],
			hidden);
	}

	public async Task<KeptFilesResponse> KeepAsync(string libraryId, KeepFilesRequest request, CancellationToken cancellation)
	{
		var keeping = ChosenIds.From(request.Files, CouldntKeep);
		var others = ChosenIds.From(request.Others, CouldntKeep);
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		return await library.OneMoveAtATimeAsync(() => KeepAsync(library, keeping, others, cancellation), cancellation);
	}

	public async Task KeepAllAsync(string libraryId, KeepAllFilesRequest request, CancellationToken cancellation)
	{
		var ids = ChosenIds.From(request.Files, CouldntKeepAll);
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		var shown = await db.Files
			.Where(f => ids.Contains(f.FileId) && f.ImageId != null)
			.GroupBy(f => f.ImageId!.Value)
			.ToDictionaryAsync(g => g.Key, g => g.Count(), cancellation);
		if (shown.Count == 0)
		{
			throw RefusedException.NotFound($"{CouldntKeepAll}: none of them is a file of an image in this library.");
		}

		foreach (var image in await db.Images.Where(i => shown.Keys.Contains(i.ImageId)).ToListAsync(cancellation))
		{
			image.FilesKept = shown[image.ImageId];
		}

		await db.SaveChangesAsync(cancellation);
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

	private static SinceRead? ChangeOf(Library library, LibraryFile file)
	{
		var info = new FileInfo(library.PathOf(file.Path));
		return file.Missing || !info.Exists ? SinceRead.Gone
			: info.Length != file.Size || info.LastWriteTimeUtc != file.DateModified ? SinceRead.Changed
			: null;
	}

	private static string WhatChanged(IReadOnlyList<ChangedFile> files)
	{
		bool one = files.Count == 1;
		string why = files.Select(f => f.Change).Distinct().Count() > 1 ? "they've gone or changed since kura read them"
			: files[0].Change == SinceRead.Gone ? (one ? "it isn't there any more" : "they aren't there any more")
			: one ? "it's changed since kura read it"
			: "they've changed since kura read them";
		return $"{LibraryTrash.Named([.. files.Select(f => f.Path)])}: {why}";
	}

	private static string NotKept(IReadOnlyList<ChangedFile> notKept) =>
		$"Couldn't keep {WhatChanged(notKept)}, so kura left {(notKept.Count == 1 ? "its image's" : "their images'")} other files where they are.";

	private async Task<KeptFilesResponse> KeepAsync(Library library, List<int> keeping, List<int> trashing, CancellationToken cancellation)
	{
		await using var db = library.OpenDb();
		var chosen = await db.Files
			.Where(f => keeping.Contains(f.FileId) && f.ImageId != null)
			.OrderBy(f => f.Path)
			.ToListAsync(cancellation);
		if (chosen.Count == 0)
		{
			throw RefusedException.NotFound($"{CouldntKeep}: none of them is a file of an image in this library.");
		}

		var imageIds = chosen.Select(f => f.ImageId!.Value).Distinct().ToList();
		var others = (await db.Files
				.Where(f => trashing.Contains(f.FileId) && !keeping.Contains(f.FileId) && f.ImageId != null && imageIds.Contains(f.ImageId.Value) && !f.Missing)
				.OrderBy(f => f.Path)
				.ToListAsync(cancellation))
			.ToLookup(f => f.ImageId!.Value);
		var notKept = new List<ChangedFile>();
		var changed = new List<ChangedFile>();
		var problems = new List<TrashProblem>();
		var trashed = new List<int>();
		var kept = new List<int>();
		int sending = 0;
		foreach (var image in chosen.GroupBy(f => f.ImageId!.Value))
		{
			var changes = image.Select(file => (file.Path, Change: ChangeOf(library, file))).ToList();
			if (changes.All(c => c.Change is not null))
			{
				notKept.Add(new ChangedFile(changes[0].Path, changes[0].Change!.Value));
				continue;
			}

			kept.Add(image.Key);
			foreach (var other in others[image.Key])
			{
				if (ChangeOf(library, other) is SinceRead.Changed)
				{
					changed.Add(new ChangedFile(other.Path, SinceRead.Changed));
					continue;
				}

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

		foreach (var image in await db.Images.Where(i => kept.Contains(i.ImageId)).ToListAsync(CancellationToken.None))
		{
			image.FilesKept = 0;
		}

		await db.SaveChangesAsync(CancellationToken.None);
		await library.RefreshAsync(db, CancellationToken.None);
		library.ImagesChanged(kept);

		var said = new List<string>();
		if (notKept.Count > 0)
		{
			said.Add(NotKept(notKept));
		}

		if (changed.Count > 0)
		{
			said.Add($"Couldn't delete {WhatChanged(changed)}.");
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

	private enum SinceRead
	{
		Gone,
		Changed,
	}

	private sealed record ChangedFile(string Path, SinceRead Change);

	private sealed record Copy(int FileId, string Path, DateTime Modified);
}
