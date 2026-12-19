using System.Linq.Expressions;
using Kura.Data;
using Kura.Tags;
using Microsoft.EntityFrameworkCore;

namespace Kura.Search;

public sealed class SearchFilter(LibraryDb db, LibraryTags tags)
{
	private const string Escape = @"\";

	private bool? _ratingsOn;

	public async Task<IReadOnlyList<Expression<Func<Image, bool>>>> PredicatesAsync(SearchQuery search, bool safe, CancellationToken cancellation)
	{
		var all = new List<Expression<Func<Image, bool>>>();
		var either = new List<Expression<Func<Image, bool>>>();
		foreach (var term in search.Terms)
		{
			var matches = await MatchesAsync(term, cancellation);
			switch (term.Mode)
			{
				case TermMode.Excluded:
					all.Add(Predicates.Not(matches));
					break;
				case TermMode.Either:
					either.Add(matches);
					break;
				default:
					all.Add(matches);
					break;
			}
		}

		if (either.Count > 0)
		{
			all.Add(Predicates.Any(either));
		}

		if (safe && await RatingsOnAsync(cancellation))
		{
			all.Add(i => i.Rating != Rating.Questionable && i.Rating != Rating.Explicit);
		}

		return all;
	}

	private async Task<Expression<Func<Image, bool>>> MatchesAsync(SearchTerm term, CancellationToken cancellation)
	{
		switch (term.Condition)
		{
			case TagCondition tag:
				return await TagAsync(tag.Name, term, cancellation);
			case WildcardCondition wildcard:
				return await WildcardAsync(wildcard.Pattern, term, cancellation);
			case RatingCondition rating:
				if (!await RatingsOnAsync(cancellation))
				{
					throw SearchRefused.Because($"ratings are off in this library, so {term.Text} can't be searched for. Turn them on in its settings.");
				}

				var ratings = rating.Ratings.ToArray();
				return i => ratings.Contains(i.Rating);
			case ArchivedCondition status:
				bool archived = status.Archived;
				return i => i.Archived == archived;
			case MediaCondition media:
				var types = media.Types.ToArray();
				return i => types.Contains(i.MediaType);
			case NumberCondition number:
				return Predicates.Between(ValueOf(number.Field), number.Min, number.Max);
			case FolderCondition folder:
				return await FolderAsync(folder.Folder, cancellation);
			default:
				throw new ArgumentOutOfRangeException(nameof(term), term.Condition, "A search term kura has no filter for.");
		}
	}

	private async Task<Expression<Func<Image, bool>>> TagAsync(string typed, SearchTerm term, CancellationToken cancellation)
	{
		string name = (await tags.NamesAsync(cancellation)).Parse(typed).Name;
		if (name.Length == 0)
		{
			throw SearchRefused.Because($"{term.WithoutOperator} has nothing to search for.");
		}

		var tag = await tags.FindAsync(name, cancellation) ?? throw SearchRefused.Because($"there's no tag called {term.WithoutOperator}.");
		int id = tag.TagId;
		return i => i.Tags.Any(t => t.TagId == id);
	}

	private async Task<Expression<Func<Image, bool>>> WildcardAsync(string typed, SearchTerm term, CancellationToken cancellation)
	{
		var (pattern, category) = (await tags.NamesAsync(cancellation)).Parse(typed);
		if (pattern.Trim('*').Length == 0 && category is null)
		{
			return i => i.Tags.Any();
		}

		string like = Escaped(pattern).Replace('*', '%');
		var matching = db.Tags.Where(t => EF.Functions.Like(t.Name, like, Escape) || t.Aliases.Any(a => EF.Functions.Like(a.Name, like, Escape)));
		if (category is { } categoryId)
		{
			matching = matching.Where(t => t.CategoryId == categoryId);
		}

		if (!await matching.AnyAsync(cancellation))
		{
			throw SearchRefused.Because($"no tag matches {term.WithoutOperator}.");
		}

		var ids = matching.Select(t => t.TagId);
		return i => i.Tags.Any(t => ids.Contains(t.TagId));
	}

	private async Task<Expression<Func<Image, bool>>> FolderAsync(string folder, CancellationToken cancellation)
	{
		string like = $"{Escaped(LibraryDb.Lower(folder))}/%";
		if (!await db.Files.AnyAsync(f => !f.Missing && f.ImageId != null && EF.Functions.Like(LibraryDb.Lower(f.Path), like, Escape), cancellation))
		{
			throw SearchRefused.Because($"there's no folder called {folder} in this library.");
		}

		return i => i.Files.Any(f => !f.Missing && EF.Functions.Like(LibraryDb.Lower(f.Path), like, Escape));
	}

	private static Expression<Func<Image, long>> ValueOf(NumberField field) => field switch
	{
		NumberField.Width => i => i.Width,
		NumberField.Height => i => i.Height,
		NumberField.Size => i => i.Size,
		NumberField.TagCount => i => i.Tags.Count(),
		_ => throw new ArgumentOutOfRangeException(nameof(field), field, "A number kura can't search by."),
	};

	private async Task<bool> RatingsOnAsync(CancellationToken cancellation) => _ratingsOn ??= await db.RatingsOnAsync(cancellation);

	private static string Escaped(string text) => text.Replace(Escape, Escape + Escape).Replace("%", @"\%").Replace("_", @"\_");
}
