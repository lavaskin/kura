namespace Kura.Models;

public sealed record ChangeTagRequest(string? Name, int? CategoryId, string? Description, bool? Merge);
