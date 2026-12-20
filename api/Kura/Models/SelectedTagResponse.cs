namespace Kura.Models;

public sealed record SelectedTagResponse(int Id, string Name, int CategoryId, int Count, int Given, IReadOnlyList<string> ImpliedBy);
