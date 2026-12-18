using Kura.Data;
using Kura.Models;
using Microsoft.EntityFrameworkCore;

namespace Kura.Tags;

public sealed class LibraryTags(LibraryDb db, TimeProvider time)
{
	public IQueryable<TagResponse> Responses(IQueryable<Tag> tags) => tags.Select(t => new TagResponse(
		t.TagId,
		t.Name,
		t.Category,
		db.ImageTags.Count(shown => shown.TagId == t.TagId && shown.Image!.Files.Any(f => !f.Missing))));

	public IQueryable<TagResponse> MostUsed(IQueryable<Tag> tags, int skip, int take)
	{
		var shown = db.Files.Where(f => !f.Missing && f.ImageId != null).Select(f => f.ImageId!.Value);
		var counts = db.ImageTags
			.Where(t => shown.Contains(t.ImageId))
			.GroupBy(t => t.TagId)
			.Select(g => new { TagId = g.Key, Count = g.Count() });
		var counted =
			from tag in tags
			join count in counts on tag.TagId equals count.TagId into matched
			from count in matched.DefaultIfEmpty()
			select new { tag.TagId, tag.Name, tag.Category, Count = (int?)count.Count ?? 0 };
		return counted
			.OrderByDescending(t => t.Count)
			.ThenBy(t => t.Name)
			.Skip(skip)
			.Take(take)
			.Select(t => new TagResponse(t.TagId, t.Name, t.Category, t.Count));
	}

	public async Task<Tag?> FindAsync(string name, CancellationToken cancellation) =>
		await db.Tags.SingleOrDefaultAsync(t => t.Name == name, cancellation)
		?? await db.TagAliases.Where(a => a.Name == name).Select(a => a.Tag).SingleOrDefaultAsync(cancellation);

	public Tag Add(string name, TagCategory category) =>
		db.Tags.Add(new Tag { Name = name, Category = category, DateAdded = time.GetUtcNow().UtcDateTime }).Entity;

	public async Task<Tag> FindOrCreateAsync(string? typed, string refusal, CancellationToken cancellation)
	{
		var (name, category) = TagNames.Parse(typed);
		var tag = await FindAsync(TagNames.Required(name, refusal), cancellation);
		if (tag is null)
		{
			tag = Add(name, category ?? TagCategory.General);
			await db.SaveChangesAsync(cancellation);
		}

		return tag;
	}

	public async Task<TagGraph> GraphAsync(CancellationToken cancellation) =>
		new(await db.TagImplications.Select(i => new Implication(i.TagId, i.ImpliedTagId)).ToListAsync(cancellation));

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
		var graph = rows.Any(r => r.Implied) ? await GraphAsync(cancellation) : new TagGraph([]);
		var implying = graph.Implying(rows.Where(r => r.Source != null).Select(r => r.TagId));
		return
		[
			.. rows
				.Select(r => (Row: r, Tag: tags[r.TagId]))
				.OrderBy(t => t.Tag.Category)
				.ThenBy(t => t.Tag.Name, StringComparer.Ordinal)
				.Select(t => new ImageTagResponse(
					t.Tag.Id,
					t.Tag.Name,
					t.Tag.Category,
					t.Tag.Count,
					t.Row.Source,
					t.Row.Implied ? [.. implying[t.Tag.Id].Select(id => tags[id].Name).Order(StringComparer.Ordinal)] : [])),
		];
	}
}
