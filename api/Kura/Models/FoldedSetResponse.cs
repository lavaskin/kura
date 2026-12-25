namespace Kura.Models;

public sealed record FoldedSetResponse(int Id, IReadOnlyList<FoldedImageResponse> Images, IReadOnlyList<int> HiddenIds);
