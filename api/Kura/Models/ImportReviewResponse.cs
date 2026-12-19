namespace Kura.Models;

public sealed record ImportReviewResponse(
	IReadOnlyList<int> Levels,
	bool Nested,
	IReadOnlyList<ImportNameResponse> Names,
	IReadOnlyList<ImportFolderResponse> Folders);
