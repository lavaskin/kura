using Kura.Data;
using Kura.Indexing;
using Kura.Models;

namespace Kura.Libraries;

public sealed record IndexingProgress(int Done, int Found);

public sealed record ImportProgress(int Done, int Images);

public sealed record TidyProgress(int Done, int Files, bool Undoing);

public sealed record LookUpProgress(int Done, int Images);

public sealed record LookUpResult(int Images, int Found);

public sealed record LibraryStatus(
	LibraryState State,
	string? Reason,
	int ImageCount,
	int UnreadableCount,
	int IgnoredCount,
	int DuplicateCount,
	int SimilarCount,
	int SimilarAlike,
	IndexingProgress? Indexing,
	DateTime? IndexedAt,
	int NewestImageId,
	bool Ratings,
	ImportProgress? Importing,
	DateTime? ImportedAt,
	bool KeepSorted,
	DateTime? TidiedAt,
	TidyProgress? Tidying,
	int UnmovedCount,
	IReadOnlyList<int> Levels,
	bool NestedLevels,
	int? FallbackCategoryId,
	DateTime? MovedAt,
	DateTime? RestoredAt,
	string? ImportError,
	string? IndexingError,
	string? TidyError,
	LookUpFrom LookUpFrom,
	bool LookUpAutomatically,
	bool SuggestExistingOnly,
	LookUpProgress? LookingUp,
	LookUpResult? LastLookUp,
	string? LookUpError)
{
	public static readonly LibraryStatus Opening = new(LibraryState.Opening, null, 0, 0, 0, 0, 0, PerceptualHashes.DefaultAlike, null, null, 0, true, null, null, false, null, null, 0, [], true, null, null, null, null, null, null, LookUpFrom.Inbox, false, false, null, null, null);

	public string? Error => Reason is null ? null : $"Couldn't open the library: {Reason}";
}
