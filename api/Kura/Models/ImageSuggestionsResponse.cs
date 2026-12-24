using Kura.Data;

namespace Kura.Models;

public sealed record ImageSuggestionsResponse(int? PostId, Rating? Rating, IReadOnlyList<SuggestedTagResponse> Tags);
