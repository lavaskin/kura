namespace Kura.Models;

public sealed record LibraryResponse(
	string Id,
	string Name,
	string Path,
	LibraryState State,
	string? Error,
	int ImageCount,
	int UnreadableCount,
	int IgnoredCount,
	IndexingResponse? Indexing,
	DateTime? IndexedAt,
	int NewestImageId,
	bool Ratings,
	ImportingResponse? Importing,
	DateTime? ImportedAt,
	bool KeepSorted,
	DateTime? TidiedAt,
	TidyingResponse? Tidying,
	int UnmovedCount,
	IReadOnlyList<int> Levels,
	DateTime? MovedAt);
