namespace Kura.Models;

public sealed record TagImagesRequest(
	IReadOnlyList<int>? Ids,
	string? Name,
	int? TagId = null,
	ImageListRequest? Matching = null,
	int? Through = null) : IImageChoice;
