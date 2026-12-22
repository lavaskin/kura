namespace Kura.Models;

public sealed record FoldedSetResponse(int Id, IReadOnlyList<int> Ids, IReadOnlyList<int> HiddenIds);
