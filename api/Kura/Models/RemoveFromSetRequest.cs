namespace Kura.Models;

public sealed record RemoveFromSetRequest(IReadOnlyList<int>? Ids, ImageListRequest? Matching = null, int? Through = null) : IImageChoice;
