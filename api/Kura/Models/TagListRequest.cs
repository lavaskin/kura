using Kura.Data;

namespace Kura.Models;

public sealed record TagListRequest(string? Search, TagCategory[]? Category, TagSort? Sort, int? Offset, int? Limit);
