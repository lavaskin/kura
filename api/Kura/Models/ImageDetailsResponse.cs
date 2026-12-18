namespace Kura.Models;

public sealed record ImageDetailsResponse(
	ImageResponse Image,
	IReadOnlyList<ImageFileResponse> Files,
	ImageResponse? Previous,
	ImageResponse? Next);
