namespace Kura.Models;

public sealed record MakeSetRequest(IReadOnlyList<int>? Ids, ImageListRequest? Matching = null, int? Through = null) : IImageChoice;
