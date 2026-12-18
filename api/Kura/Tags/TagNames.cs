using System.Text.RegularExpressions;
using Kura.Data;
using Kura.Http;

namespace Kura.Tags;

public sealed record TypedTag(string Name, TagCategory? Category);

public static partial class TagNames
{
	private static readonly Dictionary<string, TagCategory> Prefixes = new()
	{
		["artist"] = TagCategory.Artist,
		["art"] = TagCategory.Artist,
		["series"] = TagCategory.Series,
		["copyright"] = TagCategory.Series,
		["copy"] = TagCategory.Series,
		["character"] = TagCategory.Character,
		["char"] = TagCategory.Character,
		["general"] = TagCategory.General,
		["gen"] = TagCategory.General,
		["meta"] = TagCategory.Meta,
	};

	public static string Normalise(string? text) => Whitespace().Replace((text ?? "").Trim().ToLowerInvariant(), "_");

	public static TypedTag Parse(string? typed)
	{
		string text = typed ?? "";
		int colon = text.IndexOf(':');
		return colon > 0 && Prefixes.TryGetValue(text[..colon].Trim().ToLowerInvariant(), out var category)
			? new TypedTag(Normalise(text[(colon + 1)..]), category)
			: new TypedTag(Normalise(text), null);
	}

	public static string Required(string name, string refusal) =>
		WhyNot(name) is { } why ? throw RefusedException.BadRequest($"{refusal}: {why}") : name;

	public static string? WhyNot(string name) =>
		name.Length == 0 ? "a tag needs a name."
		: name[0] is '-' or '~' ? $"a tag's name can't start with {name[0]}, which searches use."
		: name.Contains('*') ? "a tag's name can't have a *, which searches use."
		: Parse(name).Category is not null ? $"a tag's name can't start with {name[..(name.IndexOf(':') + 1)]}, which sets a tag's category."
		: null;

	[GeneratedRegex(@"\s+")]
	private static partial Regex Whitespace();
}
