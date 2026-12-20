namespace Kura.Models;

public sealed record DeleteImagesRequest(IReadOnlyList<int>? Ids, ImageListRequest? Matching = null, int? Through = null) : IImageChoice;
