namespace Kura.Models;

public sealed record TagDetailsResponse(
	TagResponse Tag,
	string Description,
	IReadOnlyList<string> Aliases,
	IReadOnlyList<TagResponse> Parents,
	IReadOnlyList<TagResponse> Children);
