namespace Kura.Models;

public sealed record TagCompletionResponse(int Id, string Name, int CategoryId, int Count, string? Alias);
