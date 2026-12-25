namespace Kura.Libraries;

public sealed class TrashBatch(LibraryTrash trash, Library library, ILogger logger) : IDisposable
{
	private readonly List<(string Path, string Trashed)> _moved = [];

	public TrashProblem? Send(string path, out string? trashed)
	{
		var problem = trash.Send(library, path, out trashed);
		if (trashed is not null)
		{
			_moved.Add((path, trashed));
		}

		return problem;
	}

	public void Saved() => _moved.Clear();

	public void Dispose()
	{
		foreach (var (path, trashed) in _moved)
		{
			if (trash.Restore(library, path, trashed) is { } problem)
			{
				logger.LogError(problem.Problem, "Couldn't put {Path} back from the trash after saving its delete failed", path);
			}
		}

		_moved.Clear();
	}
}
