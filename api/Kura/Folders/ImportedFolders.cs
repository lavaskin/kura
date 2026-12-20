using Kura.Data;
using Microsoft.EntityFrameworkCore;

namespace Kura.Folders;

public sealed class ImportedFolders(IReadOnlyDictionary<string, bool> corrections, IReadOnlyDictionary<string, bool> kinds)
{
	public static async Task<ImportedFolders> ReadAsync(LibraryDb db, CancellationToken cancellation)
	{
		var choices = await db.ImportChoices.AsNoTracking()
			.Where(c => c.Kind == ImportChoiceKind.Correction || c.Same)
			.Select(c => new { c.Kind, c.Key, c.Inbox })
			.ToListAsync(cancellation);
		return new ImportedFolders(
			choices.Where(c => c.Kind == ImportChoiceKind.Correction).ToDictionary(c => c.Key, c => c.Inbox, StringComparer.Ordinal),
			choices.Where(c => c.Kind == ImportChoiceKind.Name).ToDictionary(c => c.Key, c => c.Inbox, StringComparer.Ordinal));
	}

	public bool IsInbox(string folder) =>
		folder == LibraryFolders.Root
			? corrections.GetValueOrDefault(LibraryFolders.Root, true)
			: LibraryFolders.Chain(folder).Skip(1).Any(GivesInbox);

	public bool CanHoldTag(string folder) =>
		!IsInbox(folder) && (corrections.ContainsKey(folder) || !kinds.ContainsKey(FolderReviewer.KeyOf(LibraryFolders.NameOf(folder))));

	public bool GivesInbox(string folder) =>
		corrections.TryGetValue(folder, out bool corrected)
			? corrected
			: kinds.GetValueOrDefault(FolderReviewer.KeyOf(LibraryFolders.NameOf(folder)));
}
