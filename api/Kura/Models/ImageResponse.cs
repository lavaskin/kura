using Kura.Data;

namespace Kura.Models;

public sealed record ImageResponse(
	int Id,
	string Sha256,
	string Md5,
	int Width,
	int Height,
	MediaType MediaType,
	double? DurationSeconds,
	bool Archived,
	string FileName);
