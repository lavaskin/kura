namespace Kura.Models;

public sealed record AddLibraryRequest(string? Path, bool? Ratings = null, bool? Suggestions = null);
