using Kura.Data;

namespace Kura.Models;

public sealed record ImageSuggestionsResponse(int? PostId, string? Source, Rating? Rating, IReadOnlyList<SuggestedTagResponse> Tags);
