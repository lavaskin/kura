using Kura.Desktop;
using Microsoft.Data.Sqlite;

namespace Kura.Libraries;

public static class BackgroundFailures
{
	private const int SqliteBusy = 5;
	private const int SqliteLocked = 6;
	private const int SqliteReadOnly = 8;
	private const int SqliteIoError = 10;
	private const int SqliteCorrupt = 11;
	private const int SqliteFull = 13;
	private const int SqliteNotADatabase = 26;

	public static string Importing(Exception failure) => $"Couldn't finish importing from folders: {Why(failure)}";

	public static string Indexing(Exception failure) => $"Couldn't finish indexing: {Why(failure)}";

	public static string Tidying(Exception failure) => $"Couldn't finish tidying: {Why(failure)}";

	public static string Undoing(Exception failure) => $"Couldn't put every file back: {Why(failure)}";

	public static string KeepingSorted(Exception failure) => $"Couldn't move some images into their places: {Why(failure)}";

	public static string Why(Exception failure) => Cause(failure) switch
	{
		SqliteException { SqliteErrorCode: SqliteFull } => "the disk is full.",
		SqliteException { SqliteErrorCode: SqliteBusy or SqliteLocked } => "its database was busy for too long.",
		SqliteException { SqliteErrorCode: SqliteReadOnly } => "its database is read-only.",
		SqliteException { SqliteErrorCode: SqliteIoError } => "its database couldn't be read or written, which may be a problem with the disk.",
		SqliteException { SqliteErrorCode: SqliteCorrupt or SqliteNotADatabase } => "its database is damaged, and needs one of its snapshots put in its place.",
		UnauthorizedAccessException => "kura isn't allowed to change something in its folder.",
		IOException { HResult: Renames.Errno.NoSpace } => "the disk is full.",
		IOException { HResult: Renames.Errno.ReadOnly } => "the disk is read-only.",
		_ => "something went wrong in kura.",
	};

	private static Exception Cause(Exception failure)
	{
		for (var cause = failure; cause is not null; cause = cause.InnerException)
		{
			if (cause is SqliteException or UnauthorizedAccessException or IOException)
			{
				return cause;
			}
		}

		return failure;
	}
}
