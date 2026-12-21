namespace Kura.Models;

public sealed record FolderLevelsRequest(IReadOnlyList<int>? Levels, bool? Nested, int? Fallback);
