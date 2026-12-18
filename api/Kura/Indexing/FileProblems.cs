using Kura.Data;

namespace Kura.Indexing;

public static class FileProblems
{
	public static bool IsInFile(this FileProblem problem) =>
		problem is FileProblem.Empty or FileProblem.CutOffOrCorrupt or FileProblem.NoVideo;

	public static string Reason(this FileProblem problem) => problem switch
	{
		FileProblem.Empty => "The file is empty.",
		FileProblem.CutOffOrCorrupt => "The file is cut off or corrupt.",
		FileProblem.NoVideo => "The file has no video in it.",
		FileProblem.NotAllowed => "kura isn't allowed to read the file.",
		FileProblem.DiskError => "The file couldn't be read from the disk.",
		FileProblem.NoFfmpeg => "kura needs ffmpeg to read this kind of file, and it isn't installed.",
		FileProblem.FfmpegTookTooLong => "ffmpeg took too long to read the file.",
		_ => "Something went wrong in kura while reading the file.",
	};
}
