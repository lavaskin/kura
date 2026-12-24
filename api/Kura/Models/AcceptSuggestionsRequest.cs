namespace Kura.Models;

public sealed record AcceptSuggestionsRequest(IReadOnlyList<int>? Suggestions, bool Rating = false);
