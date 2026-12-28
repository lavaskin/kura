using Kura.Data;

namespace Kura.Models;

public sealed record ChangeLibraryRequest(
	bool? Ratings,
	bool? KeepSorted = null,
	int? SimilarAlike = null,
	LookUpFrom? LookUpFrom = null,
	bool? LookUpAutomatically = null,
	bool? SuggestExistingOnly = null,
	bool? Suggestions = null);
