namespace Kura.Models;

public sealed record DeleteUnreadableFilesRequest(IReadOnlyList<int>? Ids);
