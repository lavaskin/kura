namespace Kura.Models;

public sealed record DeletedImagesResponse(IReadOnlyList<int> Ids, string? Warning, IReadOnlyList<int> EndedSets);
