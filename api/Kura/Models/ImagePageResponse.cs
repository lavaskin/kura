namespace Kura.Models;

public sealed record ImagePageResponse(IReadOnlyList<ImageResponse> Images, string? Next);
