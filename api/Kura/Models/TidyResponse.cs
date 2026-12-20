namespace Kura.Models;

public sealed record TidyResponse(
	IReadOnlyList<int> Levels,
	TidyPlanResponse Plan,
	LastTidyResponse? Last,
	IReadOnlyList<UnmovedFileResponse> Unmoved);
