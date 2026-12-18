using Kura.Data;

namespace Kura.Indexing;

public sealed class UnreadableException(FileProblem problem, string? detail = null) : Exception(detail ?? problem.Reason())
{
	public FileProblem Problem { get; } = problem;

	public static UnreadableException Corrupt(string? detail = null) => new(FileProblem.CutOffOrCorrupt, detail);
}
