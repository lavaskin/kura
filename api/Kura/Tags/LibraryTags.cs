using Kura.Data;
using Kura.Http;
using Kura.Models;
using Microsoft.EntityFrameworkCore;

namespace Kura.Tags;

public sealed class LibraryTags(LibraryDb db, TimeProvider time)
{
	private TagNames? _names;

	public async Task<TagNames> NamesAsync(CancellationToken cancellation) => _names ??= await TagNames.OfLibraryAsync(db, cancellation);

	public async Task<int?> ExistingCategoryAsync(int? categoryId, string refusal, CancellationToken cancellation) =>
		categoryId is not { } id ? null
		: await db.Categories.AnyAsync(c => c.CategoryId == id, cancellation) ? id
		: throw NoSuchCategory(refusal);

	public static RefusedException NoSuchCategory(string refusal) =>
		RefusedException.BadRequest($"{refusal}: there's no such category in this library.");

	public IQueryable<TagResponse> Responses(IQueryable<Tag> tags) => tags.Select(t => new TagResponse(
		t.TagId,
		t.Name,
		t.CategoryId,
		db.ImageTags.Count(shown => shown.TagId == t.TagId && shown.Image!.Files.Any(f => !f.Missing))));

	public IQueryable<TagResponse> Page(IQueryable<Tag> tags, TagSort sort, int skip, int take)
	{
		if (sort == TagSort.Name)
		{
			return Responses(tags.OrderBy(t => t.Name).Skip(skip).Take(take));
		}

		var shown = db.Files.Where(f => !f.Missing && f.ImageId != null).Select(f => f.ImageId!.Value);
		var counts = db.ImageTags
			.Where(t => shown.Contains(t.ImageId))
			.GroupBy(t => t.TagId)
			.Select(g => new { TagId = g.Key, Count = g.Count() });
		var counted =
			from tag in tags
			join count in counts on tag.TagId equals count.TagId into matched
			from count in matched.DefaultIfEmpty()
			select new { tag.TagId, tag.Name, tag.CategoryId, Count = (int?)count.Count ?? 0 };
		var ordered = sort == TagSort.Least ? counted.OrderBy(t => t.Count) : counted.OrderByDescending(t => t.Count);
		return ordered
			.ThenBy(t => t.Name)
			.Skip(skip)
			.Take(take)
			.Select(t => new TagResponse(t.TagId, t.Name, t.CategoryId, t.Count));
	}

	public async Task<Tag?> FindAsync(string name, CancellationToken cancellation) =>
		await db.Tags.SingleOrDefaultAsync(t => t.Name == name, cancellation)
		?? await db.TagAliases.Where(a => a.Name == name).Select(a => a.Tag).SingleOrDefaultAsync(cancellation);

	public static string Taken(string name, Tag taken) =>
		taken.Name == name ? $"there's already a tag called {name}." : $"{name} is an alias of {taken.Name}.";

	public async Task<string?> WhyNotAliasAsync(int tagId, string name, CancellationToken cancellation) =>
		(await NamesAsync(cancellation)).WhyNot(name)
		?? (await FindAsync(name, cancellation) is { } taken && taken.TagId != tagId ? Taken(name, taken) : null);

	public Task<List<int>> ImagesTaggedAsync(int tagId, CancellationToken cancellation) =>
		db.ImageTags.Where(t => t.TagId == tagId).Select(t => t.ImageId).ToListAsync(cancellation);

	public Tag Add(string name, int categoryId) =>
		db.Tags.Add(new Tag { Name = name, CategoryId = categoryId, DateAdded = time.GetUtcNow().UtcDateTime }).Entity;

	public async Task<(Tag? Found, TypedTag Typed)> ResolveAsync(string? typed, string refusal, CancellationToken cancellation)
	{
		var read = (await NamesAsync(cancellation)).Read(typed, refusal);
		return (await FindAsync(read.Name, cancellation), read);
	}

	public async Task<(Tag Tag, bool Created)> FindOrCreateAsync(string? typed, string refusal, CancellationToken cancellation)
	{
		var (tag, read) = await ResolveAsync(typed, refusal, cancellation);
		if (tag is not null)
		{
			return (tag, false);
		}

		var created = Add(read.Name, read.CategoryId ?? await db.DefaultCategoryIdAsync(cancellation));
		await db.SaveChangesAsync(cancellation);
		return (created, true);
	}

	public Task GiveFromFoldersAsync(IReadOnlyDictionary<int, IReadOnlySet<int>> given, CancellationToken cancellation) =>
		GiveAsync(given, TagSource.Folder, cancellation);

	public async Task GiveAsync(IReadOnlyDictionary<int, IReadOnlySet<int>> given, TagSource source, CancellationToken cancellation)
	{
		var images = given.Keys.ToList();
		var rows = (await db.ImageTags.Where(t => images.Contains(t.ImageId)).ToListAsync(cancellation)).ToLookup(t => t.ImageId);
		var tagged = new List<int>();
		foreach (var (imageId, tags) in given)
		{
			var had = rows[imageId].ToDictionary(row => row.TagId);
			bool changed = false;
			foreach (int tag in tags)
			{
				if (!had.TryGetValue(tag, out var row))
				{
					db.ImageTags.Add(new ImageTag { ImageId = imageId, TagId = tag, Source = source });
					changed = true;
				}
				else if (row.Source is null)
				{
					row.Source = source;
					changed = true;
				}
			}

			if (changed)
			{
				tagged.Add(imageId);
			}
		}

		await db.SaveChangesAsync(cancellation);
		if (tagged.Count > 0)
		{
			await RecomputeImpliedAsync(await GraphAsync(cancellation), tagged, cancellation);
		}
	}

	public async Task TakeGivenAsync(int imageId, IReadOnlyCollection<int> tagIds, CancellationToken cancellation)
	{
		var ids = tagIds.Distinct().ToList();
		if (ids.Count == 0)
		{
			return;
		}

		var rows = await db.ImageTags
			.Where(t => t.ImageId == imageId && t.Source != null && ids.Contains(t.TagId))
			.ToListAsync(cancellation);
		await TakeGivenAsync(rows, cancellation);
	}

	public Task TakeGivenAsync(IReadOnlyCollection<ImageTag> rows, CancellationToken cancellation) =>
		TakeGivenAsync(rows, null, cancellation);

	public async Task TakeGivenAsync(IReadOnlyCollection<ImageTag> rows, TagGraph? graph, CancellationToken cancellation)
	{
		if (rows.Count == 0)
		{
			return;
		}

		foreach (var row in rows)
		{
			row.Source = null;
			if (!row.Implied)
			{
				db.ImageTags.Remove(row);
			}
		}

		await db.SaveChangesAsync(cancellation);
		await RecomputeImpliedAsync(graph ?? await GraphAsync(cancellation), [.. rows.Select(r => r.ImageId).Distinct()], cancellation);
	}

	public async Task<int> DeleteUnusedAsync(IReadOnlyCollection<int> tagIds, CancellationToken cancellation)
	{
		var ids = tagIds.Distinct().ToList();
		if (ids.Count == 0)
		{
			return 0;
		}

		return await db.Tags
			.Where(t => ids.Contains(t.TagId)
				&& t.Description == ""
				&& !db.ImageTags.Any(it => it.TagId == t.TagId)
				&& !db.TagAliases.Any(a => a.TagId == t.TagId)
				&& !db.TagImplications.Any(i => i.TagId == t.TagId || i.ImpliedTagId == t.TagId)
				&& !db.TriagePresets.Any(p => p.TagId == t.TagId)
				&& !db.Buckets.Any(b => b.TagId == t.TagId)
				&& !db.ImportChoiceTags.Any(c => c.TagId == t.TagId)
				&& !db.AdditionTags.Any(a => a.TagId == t.TagId))
			.ExecuteDeleteAsync(cancellation);
	}

	public Task<TagGraph> GraphAsync(CancellationToken cancellation) => TagGraph.OfLibraryAsync(db, cancellation);

	public async Task<List<int>> AddImplicationsAsync(TagGraph graph, IReadOnlyCollection<Implication> implications, CancellationToken cancellation)
	{
		foreach (var implication in implications)
		{
			graph.Add(implication);
		}

		var affected = await ImagesGivenAsync([.. implications.SelectMany(i => graph.AndImplying(i.Tag)).Distinct()], cancellation);
		db.TagImplications.AddRange(implications.Select(i => new TagImplication { TagId = i.Tag, ImpliedTagId = i.Implies }));
		await db.SaveChangesAsync(cancellation);
		await RecomputeImpliedAsync(graph, affected, cancellation);
		return affected;
	}

	public Task<List<int>> ImagesGivenAsync(IReadOnlyCollection<int> tags, CancellationToken cancellation) =>
		db.ImageTags
			.Where(t => t.Source != null && tags.Contains(t.TagId))
			.Select(t => t.ImageId)
			.Distinct()
			.ToListAsync(cancellation);

	public async Task RecomputeImpliedAsync(TagGraph graph, IReadOnlyCollection<int> images, CancellationToken cancellation)
	{
		var rows = await db.ImageTags.AsNoTracking()
			.Where(t => images.Contains(t.ImageId))
			.Select(t => new { t.ImageId, t.TagId, t.Source, t.Implied })
			.ToListAsync(cancellation);
		var implying = new Dictionary<int, List<int>>();
		var notImplying = new Dictionary<int, List<int>>();
		var dropping = new Dictionary<int, List<int>>();
		var adding = new List<ImageTag>();
		foreach (var image in rows.GroupBy(r => r.ImageId))
		{
			var implied = graph.ImpliedBy(image.Where(r => r.Source != null).Select(r => r.TagId));
			foreach (var row in image)
			{
				bool shouldBe = implied.Remove(row.TagId);
				if (shouldBe != row.Implied)
				{
					var change = shouldBe ? implying : row.Source is null ? dropping : notImplying;
					change.TryAdd(row.TagId, []);
					change[row.TagId].Add(row.ImageId);
				}
			}

			adding.AddRange(implied.Select(tag => new ImageTag { ImageId = image.Key, TagId = tag, Implied = true }));
		}

		foreach (var (tag, ids) in implying)
		{
			await db.ImageTags
				.Where(t => t.TagId == tag && ids.Contains(t.ImageId))
				.ExecuteUpdateAsync(set => set.SetProperty(t => t.Implied, true), cancellation);
		}

		foreach (var (tag, ids) in notImplying)
		{
			await db.ImageTags
				.Where(t => t.TagId == tag && ids.Contains(t.ImageId))
				.ExecuteUpdateAsync(set => set.SetProperty(t => t.Implied, false), cancellation);
		}

		foreach (var (tag, ids) in dropping)
		{
			await db.ImageTags.Where(t => t.TagId == tag && ids.Contains(t.ImageId)).ExecuteDeleteAsync(cancellation);
		}

		if (adding.Count > 0)
		{
			db.ImageTags.AddRange(adding);
			await db.SaveChangesAsync(cancellation);
		}
	}

	public async Task<IReadOnlyList<ImageTagResponse>> OfImageAsync(int imageId, CancellationToken cancellation)
	{
		var rows = await db.ImageTags
			.Where(t => t.ImageId == imageId)
			.Select(t => new { t.TagId, t.Source, t.Implied })
			.ToListAsync(cancellation);
		var ids = rows.Select(r => r.TagId).ToList();
		var tags = await Responses(db.Tags.Where(t => ids.Contains(t.TagId))).ToDictionaryAsync(t => t.Id, cancellation);
		var positions = await db.Categories.ToDictionaryAsync(c => c.CategoryId, c => c.Position, cancellation);
		var graph = rows.Any(r => r.Implied) ? await GraphAsync(cancellation) : new TagGraph([]);
		var implying = graph.Implying(rows.Where(r => r.Source != null).Select(r => r.TagId));
		return
		[
			.. rows
				.Select(r => (Row: r, Tag: tags[r.TagId]))
				.OrderBy(t => positions[t.Tag.CategoryId])
				.ThenBy(t => t.Tag.Name, StringComparer.Ordinal)
				.Select(t => new ImageTagResponse(
					t.Tag.Id,
					t.Tag.Name,
					t.Tag.CategoryId,
					t.Tag.Count,
					t.Row.Source,
					t.Row.Implied ? [.. implying[t.Tag.Id].Select(id => tags[id].Name).Order(StringComparer.Ordinal)] : [])),
		];
	}
}
