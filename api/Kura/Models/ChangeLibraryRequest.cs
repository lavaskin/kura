namespace Kura.Models;

public sealed record ChangeLibraryRequest(bool? Ratings, bool? KeepSorted = null, int? SimilarAlike = null);
