using Kura.Data;
using Kura.Http;
using Kura.Libraries;
using Kura.Models;
using Kura.Tags;
using Microsoft.EntityFrameworkCore;

namespace Kura.Suggestions;

public sealed class SuggestionService(LibraryService libraries, TimeProvider time)
{
	public async Task<ImageSuggestionsResponse> OfImageAsync(string libraryId, int imageId, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await FindAsync(db, imageId, cancellation);
		return await ImageSuggestions.OfImageAsync(db, new LibraryTags(db, time), imageId, cancellation);
	}

	public async Task LookUpAsync(string libraryId, CancellationToken cancellation) =>
		(await libraries.FindOpenAsync(libraryId, cancellation)).LookUp();

	public async Task<AcceptedSuggestionsResponse> AcceptAsync(string libraryId, int imageId, AcceptSuggestionsRequest request, CancellationToken cancellation)
	{
		const string Refusal = "Couldn't add the suggestion";
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		var image = await FindAsync(db, imageId, cancellation);
		var tags = new LibraryTags(db, time);
		var rows = await ChosenAsync(db, imageId, request.Suggestions, includeDismissed: false, cancellation);
		var names = await tags.NamesAsync(cancellation);
		var accepted = new List<Tag>();
		var created = new List<Tag>();
		foreach (var suggested in rows.Select(row => row.SuggestedTag!))
		{
			var tag = await tags.FindAsync(suggested.Name, cancellation);
			if (tag is null)
			{
				int category = ImageSuggestions.CategoryIn(names, suggested.Category) ?? await db.DefaultCategoryIdAsync(cancellation);
				tag = tags.Add(names.Required(suggested.Name, Refusal), category);
				created.Add(tag);
			}

			accepted.Add(tag);
		}

		await db.SaveChangesAsync(cancellation);
		var ids = accepted.Select(tag => tag.TagId).ToHashSet();
		var had = await db.ImageTags.Where(t => t.ImageId == imageId && t.Source != null).Select(t => t.TagId).ToListAsync(cancellation);
		if (ids.Count > 0)
		{
			await tags.GiveAsync(new Dictionary<int, IReadOnlySet<int>> { [imageId] = ids }, TagSource.Suggestion, cancellation);
		}

		if (request.Rating && image.Rating == Rating.Unrated && await db.RatingsOnAsync(cancellation))
		{
			image.Rating = await db.DanbooruLookups
				.Where(l => l.ImageId == imageId && !l.RatingDismissed)
				.Select(l => l.Rating)
				.SingleOrDefaultAsync(cancellation);
			await db.SaveChangesAsync(cancellation);
		}

		await transaction.CommitAsync(cancellation);
		library.ImagesChanged([imageId]);
		return new AcceptedSuggestionsResponse(
			[.. ids.Except(had)],
			[.. created.Select(tag => tag.TagId)],
			image.Rating,
			await tags.OfImageAsync(imageId, cancellation),
			await ImageSuggestions.OfImageAsync(db, tags, imageId, cancellation));
	}

	public async Task<UndoneSuggestionsResponse> UndoAsync(string libraryId, int imageId, UndoSuggestionsRequest request, CancellationToken cancellation)
	{
		if (request.Rating is { } requested && !Enum.IsDefined(requested))
		{
			throw RefusedException.BadRequest("Couldn't undo the suggestion: that isn't a rating.");
		}

		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		var image = await FindAsync(db, imageId, cancellation);
		var tags = new LibraryTags(db, time);
		var given = (request.Given ?? []).Distinct().ToList();
		var rows = given.Count == 0
			? []
			: await db.ImageTags
				.Where(t => t.ImageId == imageId && t.Source != null && given.Contains(t.TagId))
				.ToListAsync(cancellation);
		foreach (var row in rows)
		{
			row.Source = null;
			if (!row.Implied)
			{
				db.ImageTags.Remove(row);
			}
		}

		if (request.Rating is { } rating && await db.RatingsOnAsync(cancellation))
		{
			image.Rating = rating;
		}

		await db.SaveChangesAsync(cancellation);
		if (rows.Count > 0)
		{
			await tags.RecomputeImpliedAsync(await tags.GraphAsync(cancellation), [imageId], cancellation);
		}

		var created = (request.Created ?? []).Distinct().ToList();
		if (created.Count > 0)
		{
			await db.Tags
				.Where(t => created.Contains(t.TagId)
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

		await transaction.CommitAsync(cancellation);
		library.ImagesChanged([imageId]);
		return new UndoneSuggestionsResponse(
			image.Rating,
			await tags.OfImageAsync(imageId, cancellation),
			await ImageSuggestions.OfImageAsync(db, tags, imageId, cancellation));
	}

	public async Task<ImageSuggestionsResponse> DismissAsync(string libraryId, int imageId, DismissSuggestionsRequest request, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		await FindAsync(db, imageId, cancellation);
		foreach (var row in await SameTagAsync(db, imageId, await ChosenAsync(db, imageId, request.Suggestions, includeDismissed: true, cancellation), cancellation))
		{
			row.Dismissed = request.Dismissed;
		}

		if (request.Rating && await db.DanbooruLookups.SingleOrDefaultAsync(l => l.ImageId == imageId, cancellation) is { } lookup)
		{
			lookup.RatingDismissed = request.Dismissed;
		}

		await db.SaveChangesAsync(cancellation);
		await transaction.CommitAsync(cancellation);
		return await ImageSuggestions.OfImageAsync(db, new LibraryTags(db, time), imageId, cancellation);
	}

	private static async Task<List<Suggestion>> SameTagAsync(LibraryDb db, int imageId, List<Suggestion> chosen, CancellationToken cancellation)
	{
		if (chosen.Count == 0)
		{
			return chosen;
		}

		var chosenNames = chosen.Select(row => row.SuggestedTag!.Name).ToList();
		var tagIds = await db.Tags.Where(t => chosenNames.Contains(t.Name)).Select(t => t.TagId)
			.Concat(db.TagAliases.Where(a => chosenNames.Contains(a.Name)).Select(a => a.TagId))
			.Distinct()
			.ToListAsync(cancellation);
		if (tagIds.Count == 0)
		{
			return chosen;
		}

		var names = await db.Tags.Where(t => tagIds.Contains(t.TagId)).Select(t => t.Name)
			.Concat(db.TagAliases.Where(a => tagIds.Contains(a.TagId)).Select(a => a.Name))
			.ToListAsync(cancellation);
		var chosenIds = chosen.Select(row => row.SuggestedTagId).ToList();
		return await db.Suggestions
			.Where(s => s.ImageId == imageId && (chosenIds.Contains(s.SuggestedTagId) || names.Contains(s.SuggestedTag!.Name)))
			.ToListAsync(cancellation);
	}

	private static async Task<Image> FindAsync(LibraryDb db, int imageId, CancellationToken cancellation) =>
		await db.Images.SingleOrDefaultAsync(i => i.ImageId == imageId, cancellation) ?? throw RefusedException.NotFound("Couldn't find that image.");

	private static async Task<List<Suggestion>> ChosenAsync(LibraryDb db, int imageId, IReadOnlyList<int>? chosen, bool includeDismissed, CancellationToken cancellation)
	{
		var ids = (chosen ?? []).ToList();
		var rows = await db.Suggestions
			.Include(s => s.SuggestedTag)
			.Where(s => s.ImageId == imageId && ids.Contains(s.SuggestedTagId) && (includeDismissed || !s.Dismissed))
			.ToListAsync(cancellation);
		return ids.Count > 0 && rows.Count == 0 ? throw RefusedException.NotFound("Couldn't find those suggestions.") : rows;
	}
}
