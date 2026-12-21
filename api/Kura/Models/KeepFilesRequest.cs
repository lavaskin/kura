namespace Kura.Models;

public sealed record KeepFilesRequest(IReadOnlyList<int>? Files);
