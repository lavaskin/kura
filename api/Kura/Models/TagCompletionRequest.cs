namespace Kura.Models;

public sealed record TagCompletionRequest(string? Q, int? ParentOf, int? ChildOf, int[]? Except);
