namespace Kura.Models;

public sealed record DismissSuggestionsRequest(IReadOnlyList<int>? Suggestions, bool Rating = false, bool Dismissed = true);
