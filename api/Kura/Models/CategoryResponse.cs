using Kura.Data;

namespace Kura.Models;

public sealed record CategoryResponse(
	int Id,
	string Name,
	CategoryColour Colour,
	IReadOnlyList<string> Prefixes,
	bool Default,
	int TagCount,
	int? FolderLevel);
