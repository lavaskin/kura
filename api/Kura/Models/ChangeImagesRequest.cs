namespace Kura.Models;

public sealed record ChangeImagesRequest(IReadOnlyList<int>? Ids, bool? Archived);
