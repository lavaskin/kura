using Kura.Data;

namespace Kura.Models;

public sealed record ImageTagResponse(
	int Id,
	string Name,
	int CategoryId,
	int Count,
	TagSource? Source,
	IReadOnlyList<string> ImpliedBy);
