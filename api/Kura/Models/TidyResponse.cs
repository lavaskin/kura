namespace Kura.Models;

public sealed record TidyResponse(
	TidyPlanResponse Plan,
	LastTidyResponse? Last,
	IReadOnlyList<UnmovedFileResponse> Unmoved);
