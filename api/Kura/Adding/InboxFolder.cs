using Kura.Folders;

namespace Kura.Adding;

public static class InboxFolder
{
	public static string Choose(IEnumerable<string> folders, ImportedFolders imported) =>
		folders
			.Where(folder => folder != LibraryFolders.Root
				&& imported.GivesInbox(folder)
				&& !LibraryFolders.Chain(LibraryFolders.FolderOf(folder)).Skip(1).Any(imported.GivesInbox))
			.OrderBy(LibraryFolders.DepthOf)
			.ThenBy(LibraryFolders.NameOf, StringComparer.Ordinal)
			.ThenBy(folder => folder, StringComparer.Ordinal)
			.FirstOrDefault()
		?? LibraryFolders.Root;
}
