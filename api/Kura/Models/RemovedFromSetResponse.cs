namespace Kura.Models;

public sealed record RemovedFromSetResponse(IReadOnlyList<ImageResponse> Images, IReadOnlyList<int> EndedSets);
