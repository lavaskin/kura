using Kura.Data;

namespace Kura.Models;

public sealed record ImageResponse(
	int Id,
	string Sha256,
	string Md5,
	long Size,
	int Width,
	int Height,
	MediaType MediaType,
	double? DurationSeconds,
	bool Archived,
	bool DeletedBefore,
	Rating Rating,
	DateTime DateAdded,
	DateTime Modified,
	string FileName,
	int FileCount,
	int TagCount,
	FoldedSetResponse? Set = null);
