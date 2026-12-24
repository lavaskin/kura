using System.Text.RegularExpressions;
using Kura.Data;

namespace Kura.Suggestions;

public sealed record KnownTag(string Name, SuggestedCategory Category, string CalledAs);

public sealed partial class DanbooruFileName
{
	private const string DrawnBy = "drawn_by_";
	private const string And = "and";

	private readonly Dictionary<string, List<KnownTag>> _known = [];
	private readonly int _mostWords = 1;

	public DanbooruFileName(IEnumerable<KnownTag> known)
	{
		foreach (var tag in known)
		{
			string slug = Slug(Qualifier().Replace(tag.CalledAs, ""));
			if (slug.Length == 0)
			{
				continue;
			}

			_known.TryAdd(slug, []);
			_known[slug].Add(tag);
			_mostWords = Math.Max(_mostWords, slug.Count(c => c == '_') + 1);
		}
	}

	public static string? Md5In(string fileName) => Md5().Match(fileName) is { Success: true } match ? match.Value.ToLowerInvariant() : null;

	public static bool Matches(string fileName) => Name().IsMatch(fileName);

	public IReadOnlyList<DanbooruTag> Read(string fileName)
	{
		if (Name().Match(fileName) is not { Success: true } match)
		{
			return [];
		}

		string text = match.Groups[1].Value.ToLowerInvariant();
		int drawn = text.StartsWith(DrawnBy, StringComparison.Ordinal) ? 0 : text.LastIndexOf($"_{DrawnBy}", StringComparison.Ordinal);
		string shows = drawn < 0 ? text : text[..drawn];
		string artists = drawn < 0 ? "" : text[(text.IndexOf(DrawnBy, drawn, StringComparison.Ordinal) + DrawnBy.Length)..];
		return [.. Shown(shows).Concat(Artists(artists)).DistinctBy(tag => tag.Name)];
	}

	private IEnumerable<DanbooruTag> Artists(string text) =>
		More().Replace(text, "")
			.Split($"_{And}_", StringSplitOptions.RemoveEmptyEntries)
			.Select(slug => new DanbooruTag(Find(slug, [SuggestedCategory.Artist], slug)?.Name ?? slug, SuggestedCategory.Artist));

	private List<DanbooruTag> Shown(string text)
	{
		string[] words = More().Replace(text, $"_{And}").Split('_', StringSplitOptions.RemoveEmptyEntries);
		var found = new List<DanbooruTag>();
		var unknown = new List<string>();
		bool endsInSeries = false;
		for (int i = 0; i < words.Length;)
		{
			var (tag, length) = LongestAt(words, i, text);
			if (tag is null)
			{
				unknown.Add(words[i]);
				endsInSeries = false;
				i++;
				continue;
			}

			found.Add(new DanbooruTag(tag.Name, tag.Category));
			endsInSeries = tag.Category == SuggestedCategory.Series;
			i += length;
		}

		if (endsInSeries && found.Count == 1 && unknown.Count > 0 && !unknown.Contains(And))
		{
			found.Add(new DanbooruTag(string.Join('_', unknown), SuggestedCategory.Character));
		}

		return found;
	}

	private (KnownTag? Tag, int Length) LongestAt(string[] words, int at, string text)
	{
		for (int length = Math.Min(_mostWords, words.Length - at); length > 0; length--)
		{
			if (Find(string.Join('_', words.Skip(at).Take(length)), [SuggestedCategory.Series, SuggestedCategory.Character], text) is { } tag)
			{
				return (tag, length);
			}
		}

		return (null, 0);
	}

	private KnownTag? Find(string slug, SuggestedCategory[] categories, string text)
	{
		if (!_known.TryGetValue(slug, out var called))
		{
			return null;
		}

		var tags = called.Where(tag => categories.Contains(tag.Category)).DistinctBy(tag => tag.Name).ToList();
		if (tags.Count > 1)
		{
			tags = tags.Where(tag => Qualifier().Match(tag.CalledAs) is { Success: true } match && $"_{text}_".Contains($"_{Slug(match.Value)}_", StringComparison.Ordinal)).ToList();
		}

		return tags.Count == 1 ? tags[0] : null;
	}

	private static string Slug(string name) => NotSlug().Replace(name.ToLowerInvariant(), "_").Trim('_');

	[GeneratedRegex(@"^__(.+?)__(?:sample[-_])?[0-9a-f]{32}(?![0-9a-f])", RegexOptions.IgnoreCase)]
	private static partial Regex Name();

	[GeneratedRegex(@"(?<![0-9a-z])[0-9a-f]{32}(?![0-9a-z])", RegexOptions.IgnoreCase)]
	private static partial Regex Md5();

	[GeneratedRegex(@"_and_\d+_more(?=_|$)")]
	private static partial Regex More();

	[GeneratedRegex(@"_\([^()]*\)$")]
	private static partial Regex Qualifier();

	[GeneratedRegex(@"[^a-z0-9]+")]
	private static partial Regex NotSlug();
}
