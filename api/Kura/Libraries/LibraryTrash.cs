using Kura.Desktop;
using Kura.Http;

namespace Kura.Libraries;

public sealed record TrashProblem(string Path, Exception Problem);

public sealed class LibraryTrash(Trash trash, ILogger<LibraryTrash> logger)
{
	public bool TrySend(Library library, string path, List<TrashProblem> problems)
	{
		try
		{
			string trashed = trash.Send(library.PathOf(path));
			logger.LogInformation("Moved {Path} in the library at {Root} to {Trashed}", path, library.Root, trashed);
			return true;
		}
		catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
		{
			return true;
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			logger.LogWarning(e, "Couldn't move {Path} in the library at {Root} to the trash", path, library.Root);
			problems.Add(new TrashProblem(path, e));
			return false;
		}
	}

	public static RefusedException CouldntDelete(string thing, int kept, int chosen, IReadOnlyList<TrashProblem> problems)
	{
		var (path, problem) = problems[0];
		string things = chosen == 1 ? $"the {thing}" : $"{kept} of the {thing}s";
		int others = problems.Count - 1;
		string files = others switch
		{
			0 => path,
			1 => $"{path} and 1 other file",
			_ => $"{path} and {others} other files",
		};
		string why = problem switch
		{
			UnauthorizedAccessException => $"kura isn't allowed to move {files} to the trash.",
			NoTrashException noTrash => $"{noTrash.Message}, so it can't move {files} there.",
			_ => $"kura couldn't move {files} to the trash.",
		};
		return RefusedException.Conflict($"Couldn't delete {things}: {why}");
	}
}
