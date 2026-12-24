using Kura.Data;

namespace Kura.Models;

public sealed record AcceptedSuggestionsResponse(
	IReadOnlyList<int> Given,
	Rating Rating,
	IReadOnlyList<ImageTagResponse> Tags,
	ImageSuggestionsResponse Suggestions);
