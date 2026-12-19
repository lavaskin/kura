using Kura.Models;

namespace Kura.Libraries;

public sealed record IndexingProgress(int Done, int Found);

public sealed record LibraryStatus(
	LibraryState State,
	string? Reason,
	int ImageCount,
	int UnreadableCount,
	int IgnoredCount,
	IndexingProgress? Indexing,
	DateTime? IndexedAt,
	int NewestImageId,
	bool Ratings)
{
	public static readonly LibraryStatus Opening = new(LibraryState.Opening, null, 0, 0, 0, null, null, 0, true);

	public string? Error => Reason is null ? null : $"Couldn't open the library: {Reason}";
}
