using System.Text.RegularExpressions;
using Kura.Data;
using Kura.Http;
using Kura.Search;
using Microsoft.EntityFrameworkCore;

namespace Kura.Tags;

public sealed record TypedTag(string Name, int? CategoryId);

public sealed partial class TagNames(IReadOnlyDictionary<string, int> prefixes)
{
	public static async Task<TagNames> OfLibraryAsync(LibraryDb db, CancellationToken cancellation)
	{
		var names = await db.Categories.Select(c => new { c.Name, c.CategoryId }).ToListAsync(cancellation);
		var prefixes = await db.CategoryPrefixes.Select(p => new { p.Name, p.CategoryId }).ToListAsync(cancellation);
		return new(names.Concat(prefixes).ToDictionary(p => p.Name, p => p.CategoryId));
	}

	public static string Normalise(string? text) => Whitespace().Replace((text ?? "").Trim().ToLowerInvariant(), "_");

	public static string? WhyNotCategoryName(string name) =>
		name.Length == 0 ? "a category needs a name." : WhyNotPrefixed(name, "a category's name");

	public static string? WhyNotPrefix(string prefix) =>
		prefix.Length == 0 ? "a prefix can't be empty." : WhyNotPrefixed(prefix, "a prefix");

	public int? CategoryOf(string prefix) => prefixes.TryGetValue(prefix, out int category) ? category : null;

	public TypedTag Parse(string? typed)
	{
		string text = typed ?? "";
		int colon = text.IndexOf(':');
		return colon > 0 && prefixes.TryGetValue(Normalise(text[..colon]), out int category)
			? new TypedTag(Normalise(text[(colon + 1)..]), category)
			: new TypedTag(Normalise(text), null);
	}

	public TypedTag Read(string? typed, string refusal)
	{
		var tag = Parse(typed);
		Required(tag.Name, refusal);
		return tag;
	}

	public string Required(string name, string refusal) =>
		WhyNot(name) is { } why ? throw RefusedException.BadRequest($"{refusal}: {why}") : name;

	public string? WhyNot(string name) =>
		name.Length == 0 ? "a tag needs a name."
		: Unsearchable(name, "a tag's name") is { } why ? why
		: SearchParser.Words.Contains(name) ? $"a tag's name can't be {name}, which searches use."
		: SearchParser.Keys.FirstOrDefault(key => name.StartsWith($"{key}:", StringComparison.Ordinal)) is { } key
			? $"a tag's name can't start with {key}:, which searches use."
		: Parse(name).CategoryId is not null ? $"a tag's name can't start with {name[..(name.IndexOf(':') + 1)]}, which sets a tag's category."
		: null;

	private static string? WhyNotPrefixed(string name, string whose) =>
		name.Contains(':') ? $"{whose} can't have a :, which comes after it when it's typed before a tag."
		: SearchParser.Keys.Contains(name) ? $"{whose} can't be {name}, which searches use."
		: Unsearchable(name, whose);

	private static string? Unsearchable(string name, string whose) =>
		name[0] is '-' or '~' ? $"{whose} can't start with {name[0]}, which searches use."
		: name.Contains('*') ? $"{whose} can't have a *, which searches use."
		: null;

	[GeneratedRegex(@"\s+")]
	private static partial Regex Whitespace();
}
