using Kura.Data;

namespace Kura.Models;

public sealed record CreateTagRequest(string? Name, TagCategory? Category);
