namespace Kura.Models;

public sealed record RetryUnreadableFilesRequest(IReadOnlyList<int>? Ids);
