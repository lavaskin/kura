using Kura.Desktop;
using Kura.Http;

namespace Kura.Libraries;

public sealed record TrashProblem(string Path, Exception Problem);

public sealed class LibraryTrash(Trash trash, ILogger<LibraryTrash> logger)
{
	public TrashProblem? Send(Library library, string path) => Send(library, path, out _);

	public TrashProblem? Send(Library library, string path, out string? trashed)
	{
		trashed = null;
		try
		{
			trashed = trash.Send(library.PathOf(path));
			logger.LogInformation("Moved {Path} in the library at {Root} to {Trashed}", path, library.Root, trashed);
			return null;
		}
		catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
		{
			return null;
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			logger.LogWarning(e, "Couldn't move {Path} in the library at {Root} to the trash", path, library.Root);
			return new TrashProblem(path, e);
		}
	}

	public TrashProblem? Restore(Library library, string path, string trashed)
	{
		try
		{
			bool forgotten = trash.Restore(trashed, library.PathOf(path));
			logger.LogInformation("Moved {Trashed} back to {Path} in the library at {Root}", trashed, path, library.Root);
			if (!forgotten)
			{
				logger.LogWarning("Couldn't delete the trash's record of {Trashed}, so the trash may still list it", trashed);
			}

			return null;
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			logger.LogWarning(e, "Couldn't move {Trashed} back to {Path} in the library at {Root}", trashed, path, library.Root);
			return new TrashProblem(path, e);
		}
	}

	public static RefusedException CouldntDelete(string thing, int kept, int chosen, IReadOnlyList<TrashProblem> problems) =>
		RefusedException.Conflict(WhyNotDeleted(thing, kept, chosen, problems));

	public static string WhyNotDeleted(string thing, int kept, int chosen, IReadOnlyList<TrashProblem> problems)
	{
		string files = Named([.. problems.Select(p => p.Path)]);
		string why = problems[0].Problem switch
		{
			UnauthorizedAccessException => $"kura isn't allowed to move {files} to the trash.",
			NoTrashException noTrash => $"{noTrash.Message}, so it can't move {files} there.",
			_ => $"kura couldn't move {files} to the trash.",
		};
		return $"Couldn't delete {Which(thing, kept, chosen)}: {why}";
	}

	public static string Named(IReadOnlyList<string> paths) => (paths.Count - 1) switch
	{
		0 => paths[0],
		1 => $"{paths[0]} and 1 other file",
		var others => $"{paths[0]} and {others} other files",
	};

	public static string Which(string thing, int some, int chosen) => chosen switch
	{
		1 => $"the {thing}",
		_ when some == chosen => $"the {chosen} {thing}s",
		_ => $"{some} of the {thing}s",
	};

	public static string BroughtBackWithout(int images, IReadOnlyList<TrashProblem> left)
	{
		var (which, whose) = images == 1 ? ("the image", "its") : ("the images", "their");
		string without = left.Count == 1 ? left[0].Path : $"{left.Count} of {whose} files";
		return $"Brought {which} back without {without}: {WhyNotBack(left[0])}";
	}

	public static string WhyNotBack(TrashProblem problem) => problem.Problem switch
	{
		FileNotFoundException or DirectoryNotFoundException => $"{problem.Path} isn't in the trash any more.",
		FileTakenException => $"there's a file at {problem.Path} already.",
		UnauthorizedAccessException => $"kura isn't allowed to move {problem.Path} back from the trash.",
		_ => $"kura couldn't move {problem.Path} back from the trash.",
	};
}
