using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Kura.Data;
using Kura.Models;
using Kura.Tags;

namespace Kura.Search;

public static partial class SearchParser
{
	private const string OrderKey = "order";
	private const string DuplicatesWord = "duplicates";
	private const string SuggestionsWord = "suggestions";

	private static readonly Dictionary<string, bool> Statuses = new()
	{
		["inbox"] = false,
		["archived"] = true,
	};

	private static readonly Dictionary<string, Rating> Ratings = new()
	{
		["g"] = Rating.General,
		["general"] = Rating.General,
		["s"] = Rating.Sensitive,
		["sensitive"] = Rating.Sensitive,
		["q"] = Rating.Questionable,
		["questionable"] = Rating.Questionable,
		["e"] = Rating.Explicit,
		["explicit"] = Rating.Explicit,
		["none"] = Rating.Unrated,
		["unrated"] = Rating.Unrated,
	};

	private static readonly Dictionary<string, MediaType> Types = new()
	{
		["image"] = MediaType.Image,
		["picture"] = MediaType.Image,
		["animation"] = MediaType.Animation,
		["video"] = MediaType.Video,
	};

	private static readonly Dictionary<string, ImageSort> Orders = new()
	{
		["added"] = ImageSort.Newest,
		["added_asc"] = ImageSort.Oldest,
		["modified"] = ImageSort.Modified,
		["size"] = ImageSort.Size,
		["resolution"] = ImageSort.Resolution,
		["random"] = ImageSort.Random,
		["tagcount"] = ImageSort.TagCount,
	};

	private static readonly string OrderNames = $"{string.Join(", ", Orders.Keys.SkipLast(1))} and {Orders.Keys.Last()}";

	private static readonly Dictionary<string, int> SizeUnits = new()
	{
		[""] = 0,
		["b"] = 0,
		["k"] = 1,
		["kb"] = 1,
		["m"] = 2,
		["mb"] = 2,
		["g"] = 3,
		["gb"] = 3,
	};

	private static readonly Dictionary<string, bool> Sets = new()
	{
		["any"] = true,
		["none"] = false,
	};

	private static readonly Dictionary<string, Func<string, string, Condition>> Readers = new()
	{
		["rating"] = (raw, value) => new RatingCondition(Listed(
			raw,
			value,
			Ratings,
			"a rating",
			"A rating is g, s, q or e, the word for one (general, sensitive, questionable or explicit), or none for unrated")),
		["type"] = (raw, value) => new MediaCondition(Listed(raw, value, Types, "a type", "A type is image, animation or video")),
		["width"] = (raw, value) => Number(raw, value, NumberField.Width, "width:>2000, width:<=1080 or width:1000..2000"),
		["height"] = (raw, value) => Number(raw, value, NumberField.Height, "height:>2000, height:<=1080 or height:1000..2000"),
		["size"] = (raw, value) => Number(raw, value, NumberField.Size, "size:>5mb, size:<=500kb or size:1mb..2mb"),
		["tagcount"] = (raw, value) => Number(raw, value, NumberField.TagCount, "tagcount:<3, tagcount:>=10 or tagcount:5..10"),
		["folder"] = Folder,
		["file"] = FileName,
		["set"] = (raw, value) => new SetCondition(Listed(
			raw,
			value,
			Sets,
			"a set filter",
			"Use set:any for images in a set or set:none for images not in one",
			single: true)[0]),
		["similar"] = Similar,
	};

	public static readonly IReadOnlyList<string> Keys = [.. Readers.Keys, OrderKey];

	public static readonly IReadOnlyList<string> Words = [.. Statuses.Keys, DuplicatesWord, SuggestionsWord];

	public static SearchQuery Parse(string? text)
	{
		var terms = new List<SearchTerm>();
		string? ordered = null;
		ImageSort? order = null;
		foreach (var (raw, unquoted) in Split(text ?? ""))
		{
			var mode = raw[0] switch
			{
				'-' => TermMode.Excluded,
				'~' => TermMode.Either,
				_ => TermMode.Required,
			};
			string content = mode == TermMode.Required ? unquoted : unquoted[1..];
			if (content.Length > 0 && content[0] is '-' or '~' && mode != TermMode.Required)
			{
				throw SearchRefused.Because($"{raw} has more than one - or ~ before it.");
			}

			int colon = content.IndexOf(':');
			string key = colon > 0 ? content[..colon].ToLowerInvariant() : "";
			string value = colon > 0 ? content[(colon + 1)..] : "";
			if (key == OrderKey)
			{
				if (mode != TermMode.Required)
				{
					throw SearchRefused.Because($"{raw} can't have {raw[0]} before it, since a search has one order.");
				}

				if (ordered is not null)
				{
					throw SearchRefused.Because($"a search can only have one order, and this one has {ordered} and {raw}.");
				}

				order = Listed(raw, value, Orders, "an order", $"The orders are {OrderNames}", single: true)[0];
				ordered = raw;
				continue;
			}

			terms.Add(new SearchTerm(raw, mode, ConditionOf(raw, content, key, value)));
		}

		return new SearchQuery(terms, order);
	}

	private static Condition ConditionOf(string raw, string content, string key, string value)
	{
		if (Readers.TryGetValue(key, out var read))
		{
			return read(raw, value);
		}

		string name = TagNames.Normalise(content);
		if (name.Length == 0)
		{
			throw SearchRefused.Because($"{raw} has nothing to search for.");
		}

		if (Statuses.TryGetValue(name, out bool archived))
		{
			return new ArchivedCondition(archived);
		}

		if (name == DuplicatesWord)
		{
			return new DuplicatesCondition();
		}

		if (name == SuggestionsWord)
		{
			return new SuggestionsCondition();
		}

		string typed = content.Contains(':') ? content.Trim() : name;
		return name.Contains('*') ? new WildcardCondition(typed) : new TagCondition(typed);
	}

	private static List<T> Listed<T>(string raw, string value, Dictionary<string, T> known, string what, string kinds, bool single = false)
	{
		string[] parts = single ? [value.Trim().ToLowerInvariant()] : value.ToLowerInvariant().Split(',', StringSplitOptions.TrimEntries);
		var listed = new List<T>();
		foreach (string part in parts)
		{
			if (!known.TryGetValue(part, out T? item))
			{
				string which = part.Length == 0 ? $"{raw} is missing {what}"
					: parts.Length == 1 ? $"{raw} isn't {what}"
					: $"{part} in {raw} isn't {what}";
				throw SearchRefused.Because($"{which}. {kinds}.");
			}

			listed.Add(item);
		}

		return [.. listed.Distinct()];
	}

	private static NumberCondition Number(string raw, string value, NumberField field, string examples)
	{
		var bad = SearchRefused.Because($"{raw} isn't {(field == NumberField.Size ? "a size" : "a number")} kura can read. Give one like {examples}.");
		string text = value.Trim().ToLowerInvariant();
		decimal Amount(string amount) => (field == NumberField.Size ? Bytes(amount) : Whole(amount)) ?? throw bad;
		try
		{
			int range = text.IndexOf("..", StringComparison.Ordinal);
			if (range >= 0)
			{
				string low = text[..range];
				string high = text[(range + 2)..];
				if (low.Length == 0 && high.Length == 0)
				{
					throw bad;
				}

				decimal? least = low.Length == 0 ? null : Amount(low);
				decimal? most = high.Length == 0 ? null : Amount(high);
				return least > most
					? throw SearchRefused.Because($"{raw} has its larger number first.")
					: Within(raw, field, least is { } min ? (long)decimal.Ceiling(min) : null, most is { } max ? (long)decimal.Floor(max) : null);
			}

			return text switch
			{
				_ when text.StartsWith(">=", StringComparison.Ordinal) => Within(raw, field, (long)decimal.Ceiling(Amount(text[2..])), null),
				_ when text.StartsWith("<=", StringComparison.Ordinal) => Within(raw, field, null, (long)decimal.Floor(Amount(text[2..]))),
				_ when text.StartsWith('>') => Within(raw, field, checked((long)decimal.Floor(Amount(text[1..])) + 1), null),
				_ when text.StartsWith('<') => Within(raw, field, null, checked((long)decimal.Ceiling(Amount(text[1..])) - 1)),
				_ => Exactly(raw, field, Amount(text.StartsWith('=') ? text[1..] : text)),
			};
		}
		catch (OverflowException)
		{
			throw bad;
		}
	}

	private static NumberCondition Exactly(string raw, NumberField field, decimal amount) =>
		amount != decimal.Truncate(amount)
			? throw SearchRefused.Because($"{raw} isn't a whole number of bytes, so no file can be that size. Give a range, like size:1mb..2mb.")
			: Within(raw, field, (long)amount, (long)amount);

	private static NumberCondition Within(string raw, NumberField field, long? min, long? max) =>
		max < 0 ? throw SearchRefused.Because($"nothing is less than 0, so no image matches {raw}.")
		: min > max ? throw SearchRefused.Because($"{raw} has no whole number of bytes in it, so no file can be that size.")
		: new(field, min, max);

	private static decimal? Whole(string amount) =>
		WholeNumber().IsMatch(amount) && decimal.TryParse(amount, NumberStyles.None, CultureInfo.InvariantCulture, out decimal whole) ? whole : null;

	private static decimal? Bytes(string amount)
	{
		var match = Size().Match(amount);
		return match.Success && decimal.TryParse(match.Groups[1].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal number)
			? number * (decimal)Math.Pow(1024, SizeUnits[match.Groups[2].Value])
			: null;
	}

	private static FolderCondition Folder(string raw, string value)
	{
		string folder = value.Trim().Trim('/');
		while (folder.StartsWith("./", StringComparison.Ordinal))
		{
			folder = folder[2..].TrimStart('/');
		}

		return folder is "" or "." ? throw SearchRefused.Because($"{raw} needs a folder, like folder:\"genshin/hu tao\".") : new FolderCondition(folder);
	}

	private static FileCondition FileName(string raw, string value)
	{
		string name = value.Trim();
		return name.Length == 0 ? throw SearchRefused.Because($"{raw} needs a file name, like file:hu_tao or file:*.png.")
			: name.Contains('/') ? throw SearchRefused.Because($"{raw} has a / in it. Use folder: to search by folder, and file: for the file's name.")
			: new FileCondition(name);
	}

	private static SimilarCondition Similar(string raw, string value) =>
		int.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int id) && id > 0
			? new SimilarCondition(id)
			: throw SearchRefused.Because($"{raw} needs an image's number, like similar:1234. The viewer's Similar images searches for one.");

	private static IEnumerable<(string Raw, string Unquoted)> Split(string text)
	{
		int i = 0;
		while (i < text.Length)
		{
			if (char.IsWhiteSpace(text[i]))
			{
				i++;
				continue;
			}

			int start = i;
			var unquoted = new StringBuilder();
			bool quoted = false;
			for (; i < text.Length && (quoted || !char.IsWhiteSpace(text[i])); i++)
			{
				char c = text[i];
				if (c == '"')
				{
					quoted = !quoted;
				}
				else if (quoted && c == '\\' && i + 1 < text.Length && text[i + 1] is '"' or '\\')
				{
					unquoted.Append(text[++i]);
				}
				else
				{
					unquoted.Append(c);
				}
			}

			string raw = text[start..i];
			if (quoted)
			{
				throw SearchRefused.Because($"the \" in {raw} isn't closed.");
			}

			if (unquoted.Length == 0)
			{
				throw SearchRefused.Because($"{raw} has nothing to search for.");
			}

			yield return (raw, unquoted.ToString());
		}
	}

	[GeneratedRegex(@"^\d+$")]
	private static partial Regex WholeNumber();

	[GeneratedRegex(@"^(\d+(?:\.\d+)?|\.\d+)(b|kb?|mb?|gb?)?$")]
	private static partial Regex Size();
}
