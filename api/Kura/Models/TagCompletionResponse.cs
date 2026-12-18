using Kura.Data;

namespace Kura.Models;

public sealed record TagCompletionResponse(int Id, string Name, TagCategory Category, int Count, string? Alias);
