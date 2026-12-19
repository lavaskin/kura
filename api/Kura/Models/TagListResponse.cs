namespace Kura.Models;

public sealed record TagListResponse(IReadOnlyList<TagResponse> Tags, int Total);
