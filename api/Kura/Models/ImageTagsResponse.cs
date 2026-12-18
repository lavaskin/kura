namespace Kura.Models;

public sealed record ImageTagsResponse(int TagId, IReadOnlyList<ImageTagResponse> Tags);
