namespace Kura.Data;

public enum FileProblem
{
	Empty = 1,
	CutOffOrCorrupt = 2,
	NoVideo = 3,
	NotAllowed = 4,
	DiskError = 5,
	NoFfmpeg = 6,
	FfmpegTookTooLong = 7,
	Unexpected = 8,
}
