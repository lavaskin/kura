namespace Kura.Models;

public sealed record ChangeUnreadableFilesRequest(IReadOnlyList<int>? Ids, bool? Ignored);
