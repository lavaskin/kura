namespace Kura.Models;

public sealed record SelectionResponse(
	int Count,
	int Inbox,
	int Archived,
	int Files,
	IReadOnlyList<RatingCountResponse> Ratings,
	IReadOnlyList<SelectedTagResponse> Tags);
