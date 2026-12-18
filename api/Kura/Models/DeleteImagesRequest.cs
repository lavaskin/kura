namespace Kura.Models;

public sealed record DeleteImagesRequest(IReadOnlyList<int>? Ids);
