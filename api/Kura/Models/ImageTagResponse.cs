using Kura.Data;

namespace Kura.Models;

public sealed record ImageTagResponse(
	int Id,
	string Name,
	TagCategory Category,
	int Count,
	TagSource? Source,
	IReadOnlyList<string> ImpliedBy);
