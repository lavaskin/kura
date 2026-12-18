using Kura.Data;

namespace Kura.Models;

public sealed record ChangeTagRequest(string? Name, TagCategory? Category, string? Description, bool? Merge);
