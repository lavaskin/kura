using Kura.Http;

namespace Kura.Libraries;

public static class ChosenIds
{
	public static List<int> From(IReadOnlyList<int>? ids, string couldnt) =>
		ids is { Count: > 0 } ? [.. ids.Distinct()] : throw RefusedException.BadRequest($"{couldnt}: choose some first.");
}
