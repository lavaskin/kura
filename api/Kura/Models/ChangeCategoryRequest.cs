using Kura.Data;

namespace Kura.Models;

public sealed record ChangeCategoryRequest(string? Name, CategoryColour? Colour, int? Position, bool? Default);
