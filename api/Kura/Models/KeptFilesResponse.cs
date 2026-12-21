namespace Kura.Models;

public sealed record KeptFilesResponse(IReadOnlyList<int> Trashed, string? Warning);
