namespace Kura.Models;

public sealed record ImportRequest(
	IReadOnlyList<int>? Levels,
	bool? Nested,
	IReadOnlyList<ImportNameRequest>? Names,
	IReadOnlyList<ImportFolderRequest>? Folders,
	bool Implications);
