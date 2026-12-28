using Kura.Data;
using Kura.Indexing;
using Kura.Models;

namespace Kura.Libraries;

public sealed record IndexingProgress(int Done, int Found);

public sealed record ImportProgress(int Done, int Images);

public sealed record TidyProgress(int Done, int Files, bool Undoing);

public sealed record LookUpProgress(int Done, int Images);

public sealed record LookUpResult(int Images, int Found);

public sealed record LibraryCounts(
	int Images,
	int Unreadable,
	int Ignored,
	int Duplicates,
	int Similar,
	int NewestImageId)
{
	public static readonly LibraryCounts Empty = new(0, 0, 0, 0, 0, 0);
}

public sealed record IndexingStatus(IndexingProgress? Progress, DateTime? IndexedAt, string? Error)
{
	public static readonly IndexingStatus Idle = new(null, null, null);
}

public sealed record ImportStatus(ImportProgress? Progress, DateTime? ImportedAt, string? Error)
{
	public static readonly ImportStatus Idle = new(null, null, null);
}

public sealed record TidyStatus(
	bool KeepSorted,
	DateTime? TidiedAt,
	TidyProgress? Progress,
	int UnmovedCount,
	IReadOnlyList<int> Levels,
	bool NestedLevels,
	int? FallbackCategoryId,
	DateTime? MovedAt,
	string? Error)
{
	public static readonly TidyStatus Initial = new(false, null, null, 0, [], true, null, null, null);
}

public sealed record LookUpStatus(
	bool Suggestions,
	LookUpFrom From,
	bool Automatically,
	bool SuggestExistingOnly,
	LookUpProgress? Progress,
	LookUpResult? Last,
	string? Error)
{
	public static readonly LookUpStatus Initial = new(true, LookUpFrom.Inbox, false, false, null, null, null);
}

public sealed record LibraryStatus(
	LibraryState State,
	string? Reason,
	LibraryCounts Counts,
	int SimilarAlike,
	bool Ratings,
	DateTime? RestoredAt,
	IndexingStatus Indexing,
	ImportStatus Import,
	TidyStatus Tidy,
	LookUpStatus LookUp)
{
	public static readonly LibraryStatus Opening = new(
		LibraryState.Opening,
		null,
		LibraryCounts.Empty,
		PerceptualHashes.DefaultAlike,
		true,
		null,
		IndexingStatus.Idle,
		ImportStatus.Idle,
		TidyStatus.Initial,
		LookUpStatus.Initial);

	public string? Error => Reason is null ? null : $"Couldn't open the library: {Reason}";
}
