using Kura.Desktop;
using Kura.Suggestions;
using Microsoft.Data.Sqlite;
using static SQLitePCL.raw;

namespace Kura.Libraries;

public static class BackgroundFailures
{
	public static string Importing(Exception failure) => $"Couldn't finish importing from folders: {Why(failure)}";

	public static string Indexing(Exception failure) => $"Couldn't finish indexing: {Why(failure)}";

	public static string Tidying(Exception failure) => $"Couldn't finish tidying: {Why(failure)}";

	public static string Undoing(Exception failure) => $"Couldn't put every file back: {Why(failure)}";

	public static string KeepingSorted(Exception failure) => $"Couldn't move some images into their places: {Why(failure)}";

	public static string LookingUp(Exception failure) => $"Couldn't finish looking up suggestions: {Why(failure)}";

	private static string Why(Exception failure) => Cause(failure) switch
	{
		DanbooruException { Message: var why } => why,
		SqliteException { SqliteErrorCode: SQLITE_FULL } => "the disk is full.",
		SqliteException { SqliteErrorCode: SQLITE_BUSY or SQLITE_LOCKED } => "its database was busy for too long.",
		SqliteException { SqliteErrorCode: SQLITE_READONLY } => "its database is read-only.",
		SqliteException { SqliteErrorCode: SQLITE_IOERR } => "its database couldn't be read or written, which may be a problem with the disk.",
		SqliteException { SqliteErrorCode: SQLITE_CORRUPT or SQLITE_NOTADB } => "its database is damaged, and needs one of its snapshots put in its place.",
		UnauthorizedAccessException => "kura isn't allowed to change something in its folder.",
		IOException { HResult: Renames.Errno.NoSpace } => "the disk is full.",
		IOException { HResult: Renames.Errno.ReadOnly } => "the disk is read-only.",
		_ => "something went wrong in kura.",
	};

	private static Exception Cause(Exception failure)
	{
		for (var cause = failure; cause is not null; cause = cause.InnerException)
		{
			if (cause is DanbooruException or SqliteException or UnauthorizedAccessException or IOException)
			{
				return cause;
			}
		}

		return failure;
	}
}
