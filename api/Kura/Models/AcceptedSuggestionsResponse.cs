using Kura.Data;

namespace Kura.Models;

public sealed record AcceptedSuggestionsResponse(
	IReadOnlyList<int> Given,
	IReadOnlyList<int> Created,
	Rating Rating,
	IReadOnlyList<ImageTagResponse> Tags,
	ImageSuggestionsResponse Suggestions);
