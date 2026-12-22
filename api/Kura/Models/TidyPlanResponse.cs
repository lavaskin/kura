namespace Kura.Models;

public sealed record TidyPlanResponse(
	int Files,
	int Folders,
	IReadOnlyList<TidyRenameResponse> Renames,
	IReadOnlyList<string> NewFolders,
	IReadOnlyList<string> InTheWay,
	IReadOnlyList<string> RemovedFolders,
	IReadOnlyList<TidyFolderResponse> Gaining,
	IReadOnlyList<TidyFolderResponse> Losing,
	bool Retrying,
	bool FlattensRatings);
