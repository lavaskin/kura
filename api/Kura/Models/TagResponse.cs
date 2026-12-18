using Kura.Data;

namespace Kura.Models;

public sealed record TagResponse(int Id, string Name, TagCategory Category, int Count);
