using Kura.Data;

namespace Kura.Models;

public sealed record UndoSuggestionsRequest(
	IReadOnlyList<int>? Given = null,
	IReadOnlyList<int>? Created = null,
	Rating? Rating = null);
