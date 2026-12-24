namespace Kura.Models;

public sealed record SimilarResponse(IReadOnlyList<ImageResponse> Images, int Suggested, int Alike);
