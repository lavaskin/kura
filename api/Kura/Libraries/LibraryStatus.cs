using Kura.Models;

namespace Kura.Libraries;

public sealed record IndexingProgress(int Done, int Found);

public sealed record LibraryStatus(
	LibraryState State,
	string? Error,
	int ImageCount,
	int UnreadableCount,
	IndexingProgress? Indexing,
	int NewestImageId)
{
	public static readonly LibraryStatus Opening = new(LibraryState.Opening, null, 0, 0, null, 0);
}
