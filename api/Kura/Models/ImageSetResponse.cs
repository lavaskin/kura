namespace Kura.Models;

public sealed record ImageSetResponse(int Id, IReadOnlyList<SetImageResponse> Images);
