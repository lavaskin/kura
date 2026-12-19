using System.Linq.Expressions;
using Kura.Data;
using Kura.Tags;
using Microsoft.EntityFrameworkCore;

namespace Kura.Search;

public sealed class SearchFilter(LibraryDb db, TimeProvider time)
{
	private const string Escape = @"\";

	private TagNames? _names;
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
				return await TagAsync(tag.Name, cancellation);
			case WildcardCondition wildcard:
				return await WildcardAsync(wildcard.Pattern, term, cancellation);
			case RatingCondition rating:
				if (!await RatingsOnAsync(cancellation))
				{
					throw SearchParser.Refused($"ratings are off in this library, so {term.Text} can't be searched for. Turn them on in its settings.");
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

	private async Task<Expression<Func<Image, bool>>> TagAsync(string typed, CancellationToken cancellation)
	{
		string name = (await NamesAsync(cancellation)).Parse(typed).Name;
		var tag = await new LibraryTags(db, time).FindAsync(name, cancellation) ?? throw SearchParser.Refused($"there's no tag called {name}.");
		int id = tag.TagId;
		return i => i.Tags.Any(t => t.TagId == id);
	}

	private async Task<Expression<Func<Image, bool>>> WildcardAsync(string typed, SearchTerm term, CancellationToken cancellation)
	{
		var (pattern, category) = (await NamesAsync(cancellation)).Parse(typed);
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
			throw SearchParser.Refused($"no tag matches {(term.Mode == TermMode.Required ? term.Text : term.Text[1..])}.");
		}

		var ids = matching.Select(t => t.TagId);
		return i => i.Tags.Any(t => ids.Contains(t.TagId));
	}

	private async Task<Expression<Func<Image, bool>>> FolderAsync(string folder, CancellationToken cancellation)
	{
		string like = $"{Escaped(folder)}/%";
		if (!await db.Files.AnyAsync(f => !f.Missing && f.ImageId != null && EF.Functions.Like(f.Path, like, Escape), cancellation))
		{
			throw SearchParser.Refused($"there's no folder called {folder} in this library.");
		}

		return i => i.Files.Any(f => !f.Missing && EF.Functions.Like(f.Path, like, Escape));
	}

	private static Expression<Func<Image, long>> ValueOf(NumberField field) => field switch
	{
		NumberField.Width => i => i.Width,
		NumberField.Height => i => i.Height,
		NumberField.Size => i => i.Size,
		_ => i => i.Tags.Count(),
	};

	private async Task<TagNames> NamesAsync(CancellationToken cancellation) => _names ??= await TagNames.OfLibraryAsync(db, cancellation);

	private async Task<bool> RatingsOnAsync(CancellationToken cancellation) => _ratingsOn ??= await db.RatingsOnAsync(cancellation);

	private static string Escaped(string text) => text.Replace(Escape, Escape + Escape).Replace("%", @"\%").Replace("_", @"\_");

}
