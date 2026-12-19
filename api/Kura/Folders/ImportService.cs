using Kura.Data;
using Kura.Http;
using Kura.Indexing;
using Kura.Libraries;
using Kura.Models;
using Kura.Tags;
using Microsoft.EntityFrameworkCore;

namespace Kura.Folders;

public sealed class ImportService(LibraryService libraries, TimeProvider time)
{
	public async Task<ImportReviewResponse> ReviewAsync(string libraryId, ImportRequest request, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		var reviewed = await ReviewFoldersAsync(library, db, request, "Couldn't review the folders", cancellation);
		return new ImportReviewResponse(
			reviewed.Choices.Levels,
			reviewed.Choices.Nested,
			[.. reviewed.Review.Names.Select(n => new ImportNameResponse(n.Name, n.Folders, n.Same, Respond(n.Gives)))],
			[
				.. reviewed.Review.Folders.Select(f => new ImportFolderResponse(
					f.Path,
					f.Path == LibraryFolders.Root ? library.Entry.Name : LibraryFolders.NameOf(f.Path),
					LibraryFolders.DepthOf(f.Path),
					reviewed.Files.GetValueOrDefault(f.Path),
					Respond(f.Gives),
					f.Origin)),
			]);
	}

	public async Task ImportAsync(string libraryId, ImportRequest request, CancellationToken cancellation)
	{
		const string Refusal = "Couldn't import the folders";
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		var reviewed = await ReviewFoldersAsync(library, db, request, Refusal, cancellation);
		var levels = reviewed.Choices.Levels;
		foreach (var category in await db.Categories.ToListAsync(cancellation))
		{
			int level = levels.ToList().IndexOf(category.CategoryId);
			category.FolderLevel = level < 0 ? null : level + 1;
		}

		(await db.Settings.SingleAsync(cancellation)).NestedLevels = reviewed.Choices.Nested;
		var tags = new LibraryTags(db, time);
		var made = new Dictionary<string, Tag>(StringComparer.Ordinal);
		var folders = new List<(string Path, List<Tag> Tags, FolderGives Gives)>();
		foreach (var folder in reviewed.Review.Folders)
		{
			var given = new List<Tag>();
			foreach (var tag in folder.Gives.Tags)
			{
				if (!made.TryGetValue(tag.Name, out var found))
				{
					found = await tags.FindOrCreateAsync(tag.Name, tag.CategoryId, Refusal, cancellation);
					made[tag.Name] = found;
				}

				given.Add(found);
			}

			folders.Add((folder.Path, given, folder.Gives));
		}

		if (request.Implications && reviewed.Choices.Nested)
		{
			await ImplyAsync(db, tags, levels, folders.ToDictionary(f => f.Path, f => f.Tags, StringComparer.Ordinal), cancellation);
		}

		await db.SaveChangesAsync(cancellation);
		await transaction.CommitAsync(cancellation);
		library.Import(new ImportPlan(folders.Select(f => new PlannedFolder(
			f.Path,
			f.Tags.Select(t => t.TagId).ToHashSet(),
			f.Gives.Ratings,
			f.Gives.Inbox))));
	}

	private async Task<Reviewed> ReviewFoldersAsync(Library library, LibraryDb db, ImportRequest request, string refusal, CancellationToken cancellation)
	{
		var onDisk = Directory.Exists(library.Root) ? FolderScan.Folders(library.Root) : new() { [LibraryFolders.Root] = 0 };
		var files = new Dictionary<string, int>(StringComparer.Ordinal);
		foreach (var (folder, count) in onDisk)
		{
			foreach (string link in LibraryFolders.Chain(folder))
			{
				files[link] = files.GetValueOrDefault(link) + count;
			}
		}

		var settings = await db.Settings.AsNoTracking().SingleAsync(cancellation);
		var categories = await db.Categories.AsNoTracking().ToListAsync(cancellation);
		var levels = request.Levels is { } chosen
			? Levels(chosen, categories, refusal)
			: [.. categories.Where(c => c.FolderLevel != null).OrderBy(c => c.FolderLevel).Select(c => c.CategoryId)];
		var names = await TagNames.OfLibraryAsync(db, cancellation);
		var existing = await ExistingAsync(db, cancellation);
		var known = categories.Select(c => c.CategoryId).ToHashSet();

		FolderGives Chosen(FolderGivesRequest? gives, string whose)
		{
			string why = $"{refusal}: {whose}";
			var ratings = gives?.Ratings ?? [];
			if (ratings.Contains(Rating.Unrated))
			{
				throw RefusedException.BadRequest($"{why}'s ratings are general, sensitive, questionable or explicit.");
			}

			if (ratings.Count > 0 && !settings.Ratings)
			{
				throw RefusedException.Conflict($"{refusal}: ratings are off in this library. Turn them on in its settings.");
			}

			var tags = new List<PlannedTag>();
			foreach (var tag in gives?.Tags ?? [])
			{
				var (name, category) = names.Read(tag.Name, why);
				if (tag.CategoryId is { } id && !known.Contains(id))
				{
					throw RefusedException.BadRequest($"{why}: there's no such category in this library.");
				}

				var planned = existing.GetValueOrDefault(name) ?? new PlannedTag(null, name, category ?? tag.CategoryId ?? settings.DefaultCategoryId);
				if (tags.All(other => other.Name != planned.Name))
				{
					tags.Add(planned);
				}
			}

			return new FolderGives(tags, Ratings.SetOf(ratings), gives?.Inbox ?? false);
		}

		var decisions = new Dictionary<string, NameDecision>(StringComparer.Ordinal);
		foreach (var name in request.Names ?? [])
		{
			decisions[FolderReviewer.KeyOf(name.Name ?? "")] = new NameDecision(name.Same, name.Gives is null ? null : Chosen(name.Gives, $"the folders named {name.Name}"));
		}

		var corrections = new Dictionary<string, FolderGives>(StringComparer.Ordinal);
		foreach (var folder in request.Folders ?? [])
		{
			string path = (folder.Path ?? "").Trim().Trim('/');
			if (!onDisk.ContainsKey(path))
			{
				throw RefusedException.BadRequest($"{refusal}: there's no folder {path} in this library.");
			}

			corrections[path] = Chosen(folder.Gives, path == LibraryFolders.Root ? "the library's own folder" : path);
		}

		var choices = new ImportChoices(levels, request.Nested ?? settings.NestedLevels, decisions, corrections);
		var reviewer = new FolderReviewer(settings.DefaultCategoryId, name => existing.GetValueOrDefault(name), name => names.WhyNot(name) is null);
		var review = reviewer.Review([.. onDisk.Keys.Order(TreeOrder.Instance)], choices);
		return new Reviewed(review, choices, files);
	}

	private static List<int> Levels(IReadOnlyList<int> chosen, List<Category> categories, string refusal)
	{
		if (chosen.Distinct().Count() != chosen.Count)
		{
			throw RefusedException.BadRequest($"{refusal}: a category can only be one folder level.");
		}

		if (chosen.Any(id => categories.All(c => c.CategoryId != id)))
		{
			throw RefusedException.BadRequest($"{refusal}: there's no such category in this library.");
		}

		return [.. chosen];
	}

	private static async Task ImplyAsync(
		LibraryDb db,
		LibraryTags tags,
		IReadOnlyList<int> levels,
		Dictionary<string, List<Tag>> folders,
		CancellationToken cancellation)
	{
		var graph = await tags.GraphAsync(cancellation);
		var added = new List<Implication>();
		foreach (var (path, given) in folders)
		{
			int depth = LibraryFolders.DepthOf(path);
			if (depth < 2 || depth > levels.Count || !folders.TryGetValue(LibraryFolders.ParentOf(path)!, out var above))
			{
				continue;
			}

			foreach (var child in given.Where(t => t.CategoryId == levels[depth - 1]))
			{
				foreach (var parent in above.Where(t => t.CategoryId == levels[depth - 2]))
				{
					var implication = new Implication(child.TagId, parent.TagId);
					if (!graph.Has(implication) && graph.LoopIfAdded(implication) is null)
					{
						graph.Add(implication);
						added.Add(implication);
					}
				}
			}
		}

		if (added.Count == 0)
		{
			return;
		}

		var affected = await tags.ImagesGivenAsync([.. added.SelectMany(i => graph.AndImplying(i.Tag)).Distinct()], cancellation);
		db.TagImplications.AddRange(added.Select(i => new TagImplication { TagId = i.Tag, ImpliedTagId = i.Implies }));
		await db.SaveChangesAsync(cancellation);
		await tags.RecomputeImpliedAsync(graph, affected, cancellation);
	}

	private static async Task<Dictionary<string, PlannedTag>> ExistingAsync(LibraryDb db, CancellationToken cancellation)
	{
		var tags = await db.Tags.Select(t => new PlannedTag(t.TagId, t.Name, t.CategoryId)).ToListAsync(cancellation);
		var byName = tags.ToDictionary(t => t.Name, StringComparer.Ordinal);
		var byId = tags.ToDictionary(t => t.Id!.Value);
		foreach (var alias in await db.TagAliases.Select(a => new { a.Name, a.TagId }).ToListAsync(cancellation))
		{
			byName.TryAdd(alias.Name, byId[alias.TagId]);
		}

		return byName;
	}

	private static FolderGivesResponse Respond(FolderGives gives) =>
		new([.. gives.Tags.Select(t => new TypedTagResponse(t.Id, t.Name, t.CategoryId))], Ratings.Listed(gives.Ratings), gives.Inbox);

	private sealed record Reviewed(Review Review, ImportChoices Choices, Dictionary<string, int> Files);

	private sealed class TreeOrder : IComparer<string>
	{
		public static readonly TreeOrder Instance = new();

		public int Compare(string? x, string? y)
		{
			string[] left = x!.Length == 0 ? [] : x.Split('/');
			string[] right = y!.Length == 0 ? [] : y.Split('/');
			for (int i = 0; i < Math.Min(left.Length, right.Length); i++)
			{
				int compared = StringComparer.OrdinalIgnoreCase.Compare(left[i], right[i]);
				if (compared == 0)
				{
					compared = StringComparer.Ordinal.Compare(left[i], right[i]);
				}

				if (compared != 0)
				{
					return compared;
				}
			}

			return left.Length.CompareTo(right.Length);
		}
	}
}
