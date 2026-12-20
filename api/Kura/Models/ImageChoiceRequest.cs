namespace Kura.Models;

public sealed record ImageChoiceRequest(IReadOnlyList<int>? Ids, ImageListRequest? Matching = null, int? Through = null) : IImageChoice;
