using Kura.Data;
using Kura.Http;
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

	public async Task<Tag> FindOrCreateAsync(string? typed, string refusal, CancellationToken cancellation)
	{
		var (name, category) = TagNames.Parse(typed);
		if (TagNames.WhyNot(name) is { } why)
		{
			throw new RefusedException(StatusCodes.Status400BadRequest, $"{refusal}: {why}");
		}

		var tag = await FindAsync(name, cancellation);
		if (tag is null)
		{
			tag = db.Tags.Add(new Tag
			{
				Name = name,
				Category = category ?? TagCategory.General,
				DateAdded = time.GetUtcNow().UtcDateTime,
			}).Entity;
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
			.Select(t => new
			{
				t.TagId,
				t.Tag!.Name,
				t.Tag.Category,
				t.Source,
				t.Implied,
				Count = db.ImageTags.Count(shown => shown.TagId == t.TagId && shown.Image!.Files.Any(f => !f.Missing)),
			})
			.ToListAsync(cancellation);
		var graph = rows.Any(r => r.Implied) ? await GraphAsync(cancellation) : null;
		var given = rows.Where(r => r.Source != null).Select(r => new GivenTag(r.TagId, r.Name)).ToList();
		return
		[
			.. rows
				.OrderBy(r => r.Category)
				.ThenBy(r => r.Name, StringComparer.Ordinal)
				.Select(r => new ImageTagResponse(
					r.TagId,
					r.Name,
					r.Category,
					r.Count,
					r.Source,
					r.Implied && graph is not null ? Implying(graph, given, r.TagId) : [])),
		];
	}

	public static IReadOnlyList<string> Implying(TagGraph graph, IEnumerable<GivenTag> given, int tag) =>
		[.. given.Where(g => graph.ImpliedBy([g.TagId]).Contains(tag)).Select(g => g.Name).Order(StringComparer.Ordinal)];

	public static string Listed(IReadOnlyList<string> names) =>
		names.Count == 1 ? names[0] : $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}";
}

public sealed record GivenTag(int TagId, string Name);
