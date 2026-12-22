namespace Kura.Models;

public sealed record ImagePageRequest(string? Cursor, int? After, int? Limit, bool Fold = true);
