namespace Kura.Models;

public sealed record DuplicatesResponse(IReadOnlyList<DuplicateResponse> Duplicates, int Hidden);
