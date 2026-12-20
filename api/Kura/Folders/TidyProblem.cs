using Kura.Desktop;

namespace Kura.Folders;

public enum TidyProblem
{
	NotAllowed,
	NameTooLong,
	OtherDisk,
	DiskFull,
	ReadOnly,
	InTheWay,
	Taken,
	Unexpected,
}

public static class TidyProblems
{
	public static TidyProblem Of(Exception problem) => problem switch
	{
		UnauthorizedAccessException => TidyProblem.NotAllowed,
		PathTooLongException => TidyProblem.NameTooLong,
		CrossDeviceException => TidyProblem.OtherDisk,
		InTheWayException => TidyProblem.InTheWay,
		FileTakenException => TidyProblem.Taken,
		IOException { HResult: Renames.Errno.NoSpace } => TidyProblem.DiskFull,
		IOException { HResult: Renames.Errno.ReadOnly } => TidyProblem.ReadOnly,
		IOException { HResult: Renames.Errno.NameTooLong } => TidyProblem.NameTooLong,
		_ => TidyProblem.Unexpected,
	};

	public static string Reason(this TidyProblem problem) => problem switch
	{
		TidyProblem.NotAllowed => "kura isn't allowed to move it.",
		TidyProblem.NameTooLong => "Its name, or its folder's, would be too long.",
		TidyProblem.OtherDisk => "Its folder is on another disk, so moving it would copy it.",
		TidyProblem.DiskFull => "The disk is full.",
		TidyProblem.ReadOnly => "The disk is read-only.",
		TidyProblem.InTheWay => "There's a file or a link where its folder would be.",
		TidyProblem.Taken => "There's another file where it was.",
		_ => "Something went wrong in kura while moving it.",
	};
}

public sealed class InTheWayException(string path)
	: IOException($"there's a file or a link at {path}, where a folder would be");
