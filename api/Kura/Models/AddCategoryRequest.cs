using Kura.Data;

namespace Kura.Models;

public sealed record AddCategoryRequest(string? Name, CategoryColour? Colour);
