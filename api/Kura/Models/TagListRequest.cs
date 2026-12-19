namespace Kura.Models;

public sealed record TagListRequest(string? Search, int[]? Category, TagSort? Sort, int? Offset, int? Limit);
