using System.Linq.Expressions;
using Kura.Data;
using Kura.Models;
using Kura.Tags;
using Microsoft.EntityFrameworkCore;

namespace Kura.Suggestions;

public static class ImageSuggestions
{
	private static readonly Dictionary<SuggestedCategory, string[]> Prefixes = new()
	{
		[SuggestedCategory.Artist] = ["artist"],
		[SuggestedCategory.Series] = ["copyright", "series"],
		[SuggestedCategory.Character] = ["character"],
		[SuggestedCategory.General] = ["general"],
	};

	private static readonly Expression<Func<Image, bool>> RatingWaiting = i =>
		i.Rating == Rating.Unrated && i.Lookup != null && i.Lookup.Rating != Rating.Unrated && !i.Lookup.RatingDismissed;

	public static IReadOnlyList<Expression<Func<Image, bool>>> Waiting(LibraryDb db, bool ratings, bool existingOnly)
	{
		var tags = existingOnly ? ExistingTagsWaiting(db) : TagsWaiting(db);
		return ratings ? [tags, RatingWaiting] : [tags];
	}

	public static int? CategoryIn(TagNames names, SuggestedCategory category) =>
		Prefixes[category].Select(names.CategoryOf).FirstOrDefault(id => id is not null);

	private static Expression<Func<Image, bool>> TagsWaiting(LibraryDb db) => i => i.Suggestions.Any(s =>
		!s.Dismissed
		&& !db.Tags.Any(t => t.Name == s.SuggestedTag!.Name && db.ImageTags.Any(has => has.TagId == t.TagId && has.ImageId == i.ImageId))
		&& !db.TagAliases.Any(a => a.Name == s.SuggestedTag!.Name && db.ImageTags.Any(has => has.TagId == a.TagId && has.ImageId == i.ImageId)));

	private static Expression<Func<Image, bool>> ExistingTagsWaiting(LibraryDb db) => i => i.Suggestions.Any(s =>
		!s.Dismissed
		&& (db.Tags.Any(t => t.Name == s.SuggestedTag!.Name && !db.ImageTags.Any(has => has.TagId == t.TagId && has.ImageId == i.ImageId))
			|| db.TagAliases.Any(a => a.Name == s.SuggestedTag!.Name && !db.ImageTags.Any(has => has.TagId == a.TagId && has.ImageId == i.ImageId))));

	public static async Task<ImageSuggestionsResponse> OfImageAsync(LibraryDb db, LibraryTags tags, int imageId, CancellationToken cancellation)
	{
		if (!await db.SuggestionsOnAsync(cancellation))
		{
			return new ImageSuggestionsResponse(null, null, []);
		}

		var lookup = await db.DanbooruLookups.AsNoTracking().SingleOrDefaultAsync(l => l.ImageId == imageId, cancellation);
		var suggested = await db.Suggestions
			.Where(s => s.ImageId == imageId && !s.Dismissed)
			.OrderBy(s => s.SuggestedTagId)
			.Select(s => new { s.SuggestedTagId, s.SuggestedTag!.Name, s.SuggestedTag.Category })
			.ToListAsync(cancellation);
		Rating? rating = lookup is { RatingDismissed: false } && lookup.Rating != Rating.Unrated && await db.RatingsOnAsync(cancellation) ? lookup.Rating : null;
		if (suggested.Count == 0)
		{
			return new ImageSuggestionsResponse(lookup?.PostId, rating, []);
		}

		var called = suggested.Select(s => s.Name).ToList();
		var known = await db.TagAliases
			.Where(a => called.Contains(a.Name))
			.Select(a => new { CalledAs = a.Name, a.Tag!.TagId, a.Tag.Name, a.Tag.CategoryId })
			.Concat(db.Tags.Where(t => called.Contains(t.Name)).Select(t => new { CalledAs = t.Name, t.TagId, t.Name, t.CategoryId }))
			.ToDictionaryAsync(t => t.CalledAs, cancellation);
		if (await db.SuggestExistingOnlyAsync(cancellation))
		{
			suggested.RemoveAll(s => !known.ContainsKey(s.Name));
		}

		var names = await tags.NamesAsync(cancellation);
		int byDefault = await db.DefaultCategoryIdAsync(cancellation);
		var positions = await db.Categories.ToDictionaryAsync(c => c.CategoryId, c => c.Position, cancellation);
		return new ImageSuggestionsResponse(
			lookup?.PostId,
			rating,
			[
				.. suggested
					.Select(s => known.TryGetValue(s.Name, out var tag)
						? new SuggestedTagResponse(s.SuggestedTagId, tag.Name, tag.CategoryId, tag.TagId)
						: new SuggestedTagResponse(s.SuggestedTagId, s.Name, CategoryIn(names, s.Category) ?? byDefault, null))
					.DistinctBy(s => (s.TagId, s.TagId is null ? s.Id : 0))
					.OrderBy(s => positions[s.CategoryId])
					.ThenBy(s => s.TagId is null)
					.ThenBy(s => s.Name, StringComparer.Ordinal),
			]);
	}
}
