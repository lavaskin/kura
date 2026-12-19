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
		var onDisk = OnDisk(library);
		await using var db = library.OpenDb();
		var (review, choices) = await ReviewFoldersAsync(db, onDisk, request, "Couldn't review the folders", cancellation);
		var files = FilesIn(onDisk);
		return new ImportReviewResponse(
			choices.Levels,
			choices.Nested,
			[.. review.Names.Select(n => new ImportNameResponse(n.Name, n.Folders, n.Same, Respond(n.Gives)))],
			[
				.. review.Folders.Select(f => new ImportFolderResponse(
					f.Path,
					f.Path == LibraryFolders.Root ? library.Entry.Name : LibraryFolders.NameOf(f.Path),
					LibraryFolders.DepthOf(f.Path),
					files.GetValueOrDefault(f.Path),
					Respond(f.Gives),
					f.Origin)),
			]);
	}

	public async Task ImportAsync(string libraryId, ImportRequest request, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		var onDisk = OnDisk(library);
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		var (review, choices) = await ReviewFoldersAsync(db, onDisk, request, "Couldn't import the folders", cancellation);
		foreach (var category in await db.Categories.ToListAsync(cancellation))
		{
			int level = choices.Levels.ToList().IndexOf(category.CategoryId);
			category.FolderLevel = level < 0 ? null : level + 1;
		}

		(await db.Settings.SingleAsync(cancellation)).NestedLevels = choices.Nested;
		var tags = await MakeTagsAsync(db, review, cancellation);
		if (request.Implications && choices.Nested)
		{
			await ImplyAsync(db, choices.Levels, review, tags, cancellation);
		}

		await db.SaveChangesAsync(cancellation);
		await transaction.CommitAsync(cancellation);
		library.Import(new ImportPlan(review.Folders.Select(f => new PlannedFolder(
			f.Path,
			f.Gives.Tags.Select(t => tags[t.Name].TagId).ToHashSet(),
			f.Gives.Ratings,
			f.Gives.Inbox))));
	}

	private static Dictionary<string, int> OnDisk(Library library) =>
		Directory.Exists(library.Root) ? FolderScan.Folders(library.Root) : new() { [LibraryFolders.Root] = 0 };

	private static Dictionary<string, int> FilesIn(Dictionary<string, int> onDisk)
	{
		var files = new Dictionary<string, int>(StringComparer.Ordinal);
		foreach (var (folder, count) in onDisk)
		{
			foreach (string link in LibraryFolders.Chain(folder))
			{
				files[link] = files.GetValueOrDefault(link) + count;
			}
		}

		return files;
	}

	private static async Task<(Review Review, ImportChoices Choices)> ReviewFoldersAsync(
		LibraryDb db,
		Dictionary<string, int> onDisk,
		ImportRequest request,
		string refusal,
		CancellationToken cancellation)
	{
		var settings = await db.Settings.AsNoTracking().SingleAsync(cancellation);
		var categories = await db.Categories.AsNoTracking().ToListAsync(cancellation);
		var levels = request.Levels is { } chosen
			? Levels(chosen, categories, refusal)
			: [.. categories.Where(c => c.FolderLevel != null).OrderBy(c => c.FolderLevel).Select(c => c.CategoryId)];
		var names = await TagNames.OfLibraryAsync(db, cancellation);
		var existing = await ExistingAsync(db, cancellation);
		var known = categories.Select(c => c.CategoryId).ToHashSet();

		ChosenGives Chosen(FolderGivesRequest? gives, string subject)
		{
			var ratings = gives?.Ratings ?? [];
			if (ratings.Contains(Rating.Unrated))
			{
				throw RefusedException.BadRequest($"{refusal}: {subject} can only be rated general, sensitive, questionable or explicit.");
			}

			if (ratings.Count > 0 && !settings.Ratings)
			{
				throw RefusedException.Conflict($"{refusal}: ratings are off in this library. Turn them on in its settings.");
			}

			var tags = new List<TypedTag>();
			foreach (var tag in gives?.Tags ?? [])
			{
				var typed = names.Read(tag.Name, refusal);
				if (tag.CategoryId is { } id && !known.Contains(id))
				{
					throw RefusedException.BadRequest($"{refusal}: there's no such category in this library.");
				}

				tags.Add(typed with { CategoryId = typed.CategoryId ?? tag.CategoryId });
			}

			return new ChosenGives(tags, Ratings.SetOf(ratings), gives?.Inbox ?? false);
		}

		var decisions = new Dictionary<string, NameDecision>(StringComparer.Ordinal);
		foreach (var name in (request.Names ?? []).Where(name => name.Name is not null))
		{
			decisions[FolderReviewer.KeyOf(name.Name!)] = new NameDecision(
				name.Same,
				name.Gives is null ? null : Chosen(name.Gives, $"every folder named {name.Name}"));
		}

		var corrections = new Dictionary<string, ChosenGives>(StringComparer.Ordinal);
		foreach (var folder in request.Folders ?? [])
		{
			string path = (folder.Path ?? "").Trim('/');
			if (!onDisk.ContainsKey(path))
			{
				throw RefusedException.BadRequest($"{refusal}: there's no folder {path} in this library.");
			}

			corrections[path] = Chosen(folder.Gives, path == LibraryFolders.Root ? "the library's own folder" : path);
		}

		var choices = new ImportChoices(levels, request.Nested ?? settings.NestedLevels, decisions, corrections);
		var reviewer = new FolderReviewer(settings.DefaultCategoryId, name => existing.GetValueOrDefault(name), name => names.WhyNot(name) is null);
		return (reviewer.Review([.. onDisk.Keys.Order(TreeOrder.Instance)], choices), choices);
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

	private async Task<Dictionary<string, Tag>> MakeTagsAsync(LibraryDb db, Review review, CancellationToken cancellation)
	{
		var planned = review.Folders.Select(f => f.Gives)
			.Concat(review.Names.Where(n => n.Decided && n.Same).Select(n => n.Gives))
			.SelectMany(gives => gives.Tags)
			.DistinctBy(tag => tag.Name)
			.ToList();
		var ids = planned.Where(t => t.Id is not null).Select(t => t.Id!.Value).ToList();
		var found = await db.Tags.Where(t => ids.Contains(t.TagId)).ToDictionaryAsync(t => t.TagId, cancellation);
		var library = new LibraryTags(db, time);
		var tags = planned.ToDictionary(t => t.Name, t => t.Id is { } id ? found[id] : library.Add(t.Name, t.CategoryId), StringComparer.Ordinal);
		await db.SaveChangesAsync(cancellation);
		return tags;
	}

	private async Task ImplyAsync(
		LibraryDb db,
		IReadOnlyList<int> levels,
		Review review,
		Dictionary<string, Tag> tags,
		CancellationToken cancellation)
	{
		var library = new LibraryTags(db, time);
		var graph = await library.GraphAsync(cancellation);
		var folders = review.Folders.ToDictionary(f => f.Path, f => f.Gives.Tags.Select(t => tags[t.Name]).ToList(), StringComparer.Ordinal);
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

		var affected = await library.ImagesGivenAsync([.. added.SelectMany(i => graph.AndImplying(i.Tag)).Distinct()], cancellation);
		db.TagImplications.AddRange(added.Select(i => new TagImplication { TagId = i.Tag, ImpliedTagId = i.Implies }));
		await db.SaveChangesAsync(cancellation);
		await library.RecomputeImpliedAsync(graph, affected, cancellation);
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
