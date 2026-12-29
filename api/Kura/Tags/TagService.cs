using Kura.Data;
using Kura.Http;
using Kura.Libraries;
using Kura.Models;
using Microsoft.EntityFrameworkCore;

namespace Kura.Tags;

public sealed class TagService(LibraryService libraries, TimeProvider time)
{
	private const int PageSize = 100;
	private const int LargestPage = 500;
	private const int Completions = 10;

	public async Task<TagListResponse> ListAsync(string libraryId, TagListRequest request, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		var tags = new LibraryTags(db, time);

		IQueryable<Tag> matching = db.Tags;
		string search = TagNames.Normalise(request.Search);
		if (search.Length > 0)
		{
			matching = matching.Where(t => t.Name.Contains(search) || t.Aliases.Any(a => a.Name.Contains(search)));
		}

		if (request.Category is { Length: > 0 } categories)
		{
			matching = matching.Where(t => categories.Contains(t.CategoryId));
		}

		int skip = Math.Max(0, request.Offset ?? 0);
		int take = Math.Clamp(request.Limit ?? PageSize, 1, LargestPage);
		var page = tags.Page(matching, request.Sort ?? TagSort.Count, skip, take);
		return new TagListResponse(await page.ToListAsync(cancellation), await matching.CountAsync(cancellation));
	}

	public async Task<IReadOnlyList<TagCompletionResponse>> AutocompleteAsync(
		string libraryId,
		TagCompletionRequest request,
		CancellationToken cancellation)
	{
		if (TagNames.Normalise(request.Q).Length == 0)
		{
			return [];
		}

		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		string start = (await TagNames.OfLibraryAsync(db, cancellation)).Parse(request.Q).Name;
		if (start.Length == 0)
		{
			return [];
		}

		string word = $"_{start}";
		IQueryable<Tag> tagsMatching = db.Tags.Where(t => t.Name.StartsWith(start) || t.Name.Contains(word));
		IQueryable<TagAlias> aliasesMatching = db.TagAliases.Where(a => a.Name.StartsWith(start) || a.Name.Contains(word));
		if (await LeftOutAsync(db, request, cancellation) is { } leftOut)
		{
			tagsMatching = tagsMatching.Where(t => !leftOut.Contains(t.TagId));
			aliasesMatching = aliasesMatching.Where(a => !leftOut.Contains(a.TagId));
		}

		var matches = tagsMatching
			.Select(t => new { Match = t.Name, t.TagId, Alias = (string?)null })
			.Concat(aliasesMatching.Select(a => new { Match = a.Name, a.TagId, Alias = (string?)a.Name }));
		var ordered = matches
			.OrderByDescending(m => m.Match == start)
			.ThenByDescending(m => m.Match.StartsWith(start))
			.ThenBy(m => m.Alias != null)
			.ThenByDescending(m => db.ImageTags.Count(t => t.TagId == m.TagId))
			.ThenBy(m => m.Match);
		var chosen = new List<(int TagId, string? Alias)>(Completions);
		var seen = new HashSet<int>();
		await foreach (var match in ordered.AsAsyncEnumerable().WithCancellation(cancellation))
		{
			if (seen.Add(match.TagId))
			{
				chosen.Add((match.TagId, match.Alias));
				if (chosen.Count == Completions)
				{
					break;
				}
			}
		}

		if (chosen.Count == 0)
		{
			return [];
		}

		var ids = chosen.Select(m => m.TagId).ToList();
		var tags = await new LibraryTags(db, time).Responses(db.Tags.Where(t => ids.Contains(t.TagId))).ToDictionaryAsync(t => t.Id, cancellation);
		return [.. chosen.Select(m => new TagCompletionResponse(m.TagId, tags[m.TagId].Name, tags[m.TagId].CategoryId, tags[m.TagId].Count, m.Alias))];
	}

	public async Task<TagResponse> FindAsync(string libraryId, string? name, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		var tags = new LibraryTags(db, time);
		var tag = await tags.FindAsync(TagNames.Normalise(name), cancellation) ?? throw NotFound();
		return await tags.Responses(db.Tags.Where(t => t.TagId == tag.TagId)).SingleAsync(cancellation);
	}

	public async Task<TypedTagResponse> ResolveAsync(string libraryId, string? name, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		var (tag, typed) = await new LibraryTags(db, time).ResolveAsync(name, "Couldn't add the tag", cancellation);
		return tag is null
			? new TypedTagResponse(null, typed.Name, typed.CategoryId)
			: new TypedTagResponse(tag.TagId, tag.Name, tag.CategoryId);
	}

	public async Task<TagResponse> CreateAsync(string libraryId, CreateTagRequest request, CancellationToken cancellation)
	{
		const string Refusal = "Couldn't make the tag";
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		var tags = new LibraryTags(db, time);
		var (taken, typed) = await tags.ResolveAsync(request.Name, Refusal, cancellation);
		if (taken is not null)
		{
			throw RefusedException.Conflict($"{Refusal}: {LibraryTags.Taken(typed.Name, taken)}");
		}

		int category = typed.CategoryId
			?? await tags.ExistingCategoryAsync(request.CategoryId, Refusal, cancellation)
			?? await db.DefaultCategoryIdAsync(cancellation);
		var tag = tags.Add(typed.Name, category);
		await db.SaveChangesAsync(cancellation);
		await transaction.CommitAsync(cancellation);
		return new TagResponse(tag.TagId, tag.Name, tag.CategoryId, 0);
	}

	public async Task<TagDetailsResponse> DetailsAsync(string libraryId, int tagId, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		return await DetailsAsync(db, tagId, cancellation);
	}

	public async Task<TagDetailsResponse> ChangeAsync(string libraryId, int tagId, ChangeTagRequest request, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		var tags = new LibraryTags(db, time);
		var tag = await db.Tags.SingleOrDefaultAsync(t => t.TagId == tagId, cancellation) ?? throw NotFound();
		int category = tag.CategoryId;
		string name = tag.Name;
		var result = tag;
		if (request.Name is not null)
		{
			result = await RenameAsync(db, tags, tag, TagNames.Normalise(request.Name), request.Merge == true, cancellation);
		}

		if (result == tag)
		{
			tag.CategoryId = await tags.ExistingCategoryAsync(request.CategoryId, $"Couldn't change {tag.Name}", cancellation) ?? tag.CategoryId;
			tag.Description = request.Description?.Trim() ?? tag.Description;
		}

		await db.SaveChangesAsync(cancellation);
		var changed = result != tag || tag.CategoryId != category || tag.Name != name ? await tags.ImagesTaggedAsync(result.TagId, cancellation) : [];
		await transaction.CommitAsync(cancellation);
		library.ImagesChanged(changed);
		return await DetailsAsync(db, result.TagId, cancellation);
	}

	public async Task DeleteAsync(string libraryId, int tagId, bool unused, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		var tags = new LibraryTags(db, time);
		var tag = await tags.Responses(db.Tags.Where(t => t.TagId == tagId)).SingleOrDefaultAsync(cancellation) ?? throw NotFound();
		if (unused && tag.Count > 0)
		{
			throw RefusedException.Conflict($"Couldn't delete {tag.Name}: {(tag.Count == 1 ? "an image has" : "images have")} it now.");
		}

		var graph = await tags.GraphAsync(cancellation);
		var affected = await tags.ImagesGivenAsync(graph.AndImplying(tagId), cancellation);
		await db.Tags.Where(t => t.TagId == tagId).ExecuteDeleteAsync(cancellation);
		graph.RemoveTag(tagId);
		await tags.RecomputeImpliedAsync(graph, affected, cancellation);
		await transaction.CommitAsync(cancellation);
		library.ImagesChanged(affected);
	}

	public async Task AddAliasAsync(string libraryId, int tagId, AddAliasRequest request, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		var tag = await db.Tags.SingleOrDefaultAsync(t => t.TagId == tagId, cancellation) ?? throw NotFound();
		const string Refusal = "Couldn't add the alias";
		var tags = new LibraryTags(db, time);
		string name = (await tags.NamesAsync(cancellation)).Required(TagNames.Normalise(request.Name), Refusal);
		if (name == tag.Name)
		{
			throw RefusedException.BadRequest($"{Refusal}: {name} is the tag's own name.");
		}

		var taken = await tags.FindAsync(name, cancellation);
		if (taken is not null && taken.TagId != tagId)
		{
			throw RefusedException.Conflict(taken.Name == name
				? $"{Refusal}: {LibraryTags.Taken(name, taken)} Rename {tag.Name} to {name} to merge them."
				: $"{Refusal}: {LibraryTags.Taken(name, taken)}");
		}

		List<int> changed = [];
		if (taken is null)
		{
			db.TagAliases.Add(new TagAlias { Name = name, TagId = tagId });
			await db.SaveChangesAsync(cancellation);
			changed = await tags.ImagesTaggedAsync(tagId, cancellation);
		}

		await transaction.CommitAsync(cancellation);
		library.ImagesChanged(changed);
	}

	public async Task RemoveAliasAsync(string libraryId, int tagId, string? name, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		string alias = TagNames.Normalise(name);
		if (await db.TagAliases.Where(a => a.TagId == tagId && a.Name == alias).ExecuteDeleteAsync(cancellation) > 0)
		{
			library.ImagesChanged(await new LibraryTags(db, time).ImagesTaggedAsync(tagId, cancellation));
		}
	}

	public Task AddParentAsync(string libraryId, int tagId, AddImplicationRequest request, CancellationToken cancellation) =>
		AddImplicationAsync(libraryId, tagId, request.Name, (tag, parent) => new Implication(tag, parent), cancellation);

	public Task AddChildAsync(string libraryId, int tagId, AddImplicationRequest request, CancellationToken cancellation) =>
		AddImplicationAsync(libraryId, tagId, request.Name, (tag, child) => new Implication(child, tag), cancellation);

	public Task RemoveParentAsync(string libraryId, int tagId, int parentId, CancellationToken cancellation) =>
		RemoveImplicationAsync(libraryId, new Implication(tagId, parentId), cancellation);

	public Task RemoveChildAsync(string libraryId, int tagId, int childId, CancellationToken cancellation) =>
		RemoveImplicationAsync(libraryId, new Implication(childId, tagId), cancellation);

	private async Task AddImplicationAsync(
		string libraryId,
		int tagId,
		string? name,
		Func<int, int, Implication> between,
		CancellationToken cancellation)
	{
		const string Refusal = "Couldn't add the implication";
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		var tags = new LibraryTags(db, time);
		if (!await db.Tags.AnyAsync(t => t.TagId == tagId, cancellation))
		{
			throw NotFound();
		}

		var (other, _) = await tags.FindOrCreateAsync(name, Refusal, cancellation);
		var implication = between(tagId, other.TagId);
		var graph = await tags.GraphAsync(cancellation);
		if (graph.Has(implication))
		{
			await transaction.CommitAsync(cancellation);
			return;
		}

		if (graph.LoopIfAdded(implication) is { } loop)
		{
			throw RefusedException.Conflict($"{Refusal}: {await PathAsync(db, loop, cancellation)} would make a loop.");
		}

		var affected = await tags.AddImplicationsAsync(graph, [implication], cancellation);
		await transaction.CommitAsync(cancellation);
		library.ImagesChanged(affected);
	}

	private async Task RemoveImplicationAsync(string libraryId, Implication implication, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		var tags = new LibraryTags(db, time);
		var graph = await tags.GraphAsync(cancellation);
		List<int> affected = [];
		if (graph.Has(implication))
		{
			affected = await tags.ImagesGivenAsync(graph.AndImplying(implication.Tag), cancellation);
			await db.TagImplications
				.Where(i => i.TagId == implication.Tag && i.ImpliedTagId == implication.Implies)
				.ExecuteDeleteAsync(cancellation);
			graph.Remove(implication);
			await tags.RecomputeImpliedAsync(graph, affected, cancellation);
		}

		await transaction.CommitAsync(cancellation);
		library.ImagesChanged(affected);
	}

	private async Task<Tag> RenameAsync(LibraryDb db, LibraryTags tags, Tag tag, string name, bool merge, CancellationToken cancellation)
	{
		string refusal = $"Couldn't rename {tag.Name}";
		(await tags.NamesAsync(cancellation)).Required(name, refusal);
		if (name == tag.Name)
		{
			return tag;
		}

		var other = await tags.FindAsync(name, cancellation);
		if (other is null || other.TagId == tag.TagId)
		{
			await db.TagAliases.Where(a => a.Name == name).ExecuteDeleteAsync(cancellation);
			tag.Name = name;
			return tag;
		}

		if (!merge)
		{
			throw RefusedException.Conflict($"{refusal}: {LibraryTags.Taken(name, other)}");
		}

		await MergeAsync(db, tags, tag, other, cancellation);
		return other;
	}

	private static async Task MergeAsync(LibraryDb db, LibraryTags tags, Tag from, Tag into, CancellationToken cancellation)
	{
		var graph = await tags.GraphAsync(cancellation);
		var merging = graph.Merge(from.TagId, into.TagId);
		if (merging.Loop is { } loop)
		{
			throw RefusedException.Conflict(
				$"Couldn't merge {from.Name} into {into.Name}: {await PathAsync(db, loop, cancellation)} would make a loop.");
		}

		var affected = await tags.ImagesGivenAsync([.. graph.AndImplying(from.TagId), .. graph.AndImplying(into.TagId)], cancellation);
		var moving = await db.ImageTags.Where(t => t.TagId == from.TagId).ToListAsync(cancellation);
		var movingImages = moving.Select(t => t.ImageId).ToList();
		var already = await db.ImageTags
			.Where(t => t.TagId == into.TagId && movingImages.Contains(t.ImageId))
			.ToDictionaryAsync(t => t.ImageId, cancellation);
		foreach (var row in moving)
		{
			if (already.TryGetValue(row.ImageId, out var kept))
			{
				kept.Source = Stronger(kept.Source, row.Source);
			}
			else
			{
				db.ImageTags.Add(new ImageTag { ImageId = row.ImageId, TagId = into.TagId, Source = row.Source, Implied = row.Implied });
			}
		}

		db.ImageTags.RemoveRange(moving);
		await db.TagAliases
			.Where(a => a.TagId == from.TagId)
			.ExecuteUpdateAsync(set => set.SetProperty(a => a.TagId, into.TagId), cancellation);
		db.TagAliases.Add(new TagAlias { Name = from.Name, TagId = into.TagId });
		db.TagImplications.AddRange(merging.Moved.Select(i => new TagImplication { TagId = i.Tag, ImpliedTagId = i.Implies }));
		if (!await db.TriagePresets.AnyAsync(p => p.TagId == into.TagId, cancellation))
		{
			await db.TriagePresets
				.Where(p => p.TagId == from.TagId)
				.ExecuteUpdateAsync(set => set.SetProperty(p => p.TagId, into.TagId), cancellation);
		}

		if (!await db.Buckets.AnyAsync(b => b.TagId == into.TagId, cancellation))
		{
			await db.Buckets
				.Where(b => b.TagId == from.TagId)
				.ExecuteUpdateAsync(set => set.SetProperty(b => b.TagId, into.TagId), cancellation);
		}

		db.Tags.Remove(from);
		await db.SaveChangesAsync(cancellation);
		await tags.RecomputeImpliedAsync(merging.Graph, affected, cancellation);
	}

	private static TagSource? Stronger(TagSource? kept, TagSource? moved) =>
		kept == TagSource.Hand || moved == TagSource.Hand ? TagSource.Hand : kept ?? moved;

	private async Task<TagDetailsResponse> DetailsAsync(LibraryDb db, int tagId, CancellationToken cancellation)
	{
		var tags = new LibraryTags(db, time);
		var tag = await tags.Responses(db.Tags.Where(t => t.TagId == tagId)).SingleOrDefaultAsync(cancellation) ?? throw NotFound();
		var details = await db.Tags
			.Where(t => t.TagId == tagId)
			.Select(t => new { t.Description, Aliases = t.Aliases.Select(a => a.Name).ToList() })
			.SingleAsync(cancellation);
		var parents = await tags.Responses(db.Tags
				.Where(t => db.TagImplications.Any(i => i.TagId == tagId && i.ImpliedTagId == t.TagId))
				.OrderBy(t => t.Name))
			.ToListAsync(cancellation);
		var children = await tags.Responses(db.Tags
				.Where(t => db.TagImplications.Any(i => i.ImpliedTagId == tagId && i.TagId == t.TagId))
				.OrderBy(t => t.Name))
			.ToListAsync(cancellation);
		return new TagDetailsResponse(tag, details.Description, [.. details.Aliases.Order(StringComparer.Ordinal)], parents, children);
	}

	private async Task<List<int>?> LeftOutAsync(LibraryDb db, TagCompletionRequest request, CancellationToken cancellation)
	{
		var leftOut = new HashSet<int>(request.Except ?? []);
		if (request.ParentOf is null && request.ChildOf is null)
		{
			return leftOut.Count == 0 ? null : [.. leftOut];
		}

		var graph = await new LibraryTags(db, time).GraphAsync(cancellation);
		if (request.ParentOf is int child)
		{
			leftOut.UnionWith(graph.CantBecomeParentsOf(child));
		}

		if (request.ChildOf is int parent)
		{
			leftOut.UnionWith(graph.CantBecomeChildrenOf(parent));
		}

		return [.. leftOut];
	}

	private static async Task<string> PathAsync(LibraryDb db, IReadOnlyList<int> loop, CancellationToken cancellation)
	{
		var ids = loop.Distinct().ToList();
		var names = await db.Tags.Where(t => ids.Contains(t.TagId)).ToDictionaryAsync(t => t.TagId, t => t.Name, cancellation);
		return string.Join(" → ", loop.Select(id => names[id]));
	}

	private static RefusedException NotFound() => RefusedException.NotFound("Couldn't find that tag.");
}
