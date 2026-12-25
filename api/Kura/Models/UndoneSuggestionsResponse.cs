using Kura.Data;

namespace Kura.Models;

public sealed record UndoneSuggestionsResponse(
	Rating Rating,
	IReadOnlyList<ImageTagResponse> Tags,
	ImageSuggestionsResponse Suggestions);
