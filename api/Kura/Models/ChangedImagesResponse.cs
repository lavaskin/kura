namespace Kura.Models;

public sealed record ChangedImagesResponse(IReadOnlyList<ImagesBeforeResponse> Before);
