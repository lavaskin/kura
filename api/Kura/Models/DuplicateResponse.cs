namespace Kura.Models;

public sealed record DuplicateResponse(ImageResponse Image, IReadOnlyList<DuplicateFileResponse> Files, int Suggested);
