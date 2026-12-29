namespace Kura.Models;

public sealed record TaggedImagesResponse(int TagId, IReadOnlyList<int> Ids, bool Created = false);
