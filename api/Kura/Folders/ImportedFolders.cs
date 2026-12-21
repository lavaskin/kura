using Kura.Data;
using Microsoft.EntityFrameworkCore;

namespace Kura.Folders;

public sealed class ImportedFolders(
	IReadOnlyDictionary<string, bool> corrections,
	IReadOnlyDictionary<string, bool> kinds,
	IReadOnlySet<string>? ratingKinds = null)
{
	public static async Task<ImportedFolders> ReadAsync(LibraryDb db, CancellationToken cancellation)
	{
		var choices = await db.ImportChoices.AsNoTracking()
			.Where(c => c.Kind == ImportChoiceKind.Correction || c.Same)
			.Select(c => new { c.Kind, c.Key, c.Inbox, c.Ratings })
			.ToListAsync(cancellation);
		var named = choices.Where(c => c.Kind == ImportChoiceKind.Name).ToList();
		return new ImportedFolders(
			choices.Where(c => c.Kind == ImportChoiceKind.Correction).ToDictionary(c => c.Key, c => c.Inbox, StringComparer.Ordinal),
			named.ToDictionary(c => c.Key, c => c.Inbox, StringComparer.Ordinal),
			named.Where(c => c.Ratings != RatingSet.None).Select(c => c.Key).ToHashSet(StringComparer.Ordinal));
	}

	public bool IsInbox(string folder) => LibraryFolders.Chain(folder).Skip(1).Any(GivesInbox);

	public bool CanHoldTag(string folder) =>
		!IsInbox(folder) && (corrections.ContainsKey(folder) || !kinds.ContainsKey(FolderReviewer.KeyOf(LibraryFolders.NameOf(folder))));

	public bool GivesInbox(string folder) =>
		corrections.TryGetValue(folder, out bool corrected)
			? corrected
			: kinds.GetValueOrDefault(FolderReviewer.KeyOf(LibraryFolders.NameOf(folder)));

	public bool RatesByName(string folder) =>
		folder != LibraryFolders.Root
		&& !corrections.ContainsKey(folder)
		&& ratingKinds?.Contains(FolderReviewer.KeyOf(LibraryFolders.NameOf(folder))) == true;
}
