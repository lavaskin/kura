namespace Kura.Models;

public sealed record UntagImagesRequest(
	IReadOnlyList<int>? Ids,
	int TagId,
	ImageListRequest? Matching = null,
	int? Through = null,
	bool DeleteIfUnused = false) : IImageChoice;
