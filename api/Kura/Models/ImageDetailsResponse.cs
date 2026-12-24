namespace Kura.Models;

public sealed record ImageDetailsResponse(
	ImageResponse Image,
	IReadOnlyList<ImageFileResponse> Files,
	IReadOnlyList<ImageTagResponse> Tags,
	ImageSuggestionsResponse Suggestions,
	ImageResponse? Previous,
	ImageResponse? Next,
	int? Remaining = null,
	ImageSetResponse? Set = null,
	int SimilarCount = 0,
	string? Source = null);
