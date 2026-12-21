using System.Runtime.InteropServices;
using System.Text;

namespace Kura.Desktop;

public sealed class FileTakenException(string path)
	: IOException($"there's a file at {path} already");

public sealed class CrossDeviceException(string from, string to)
	: IOException($"{from} and {to} are on different devices, so moving it would copy it");

public static class Renames
{
	private const int CurrentFolder = -100;
	private const uint NoReplace = 1;

	public static void Rename(string from, string to)
	{
		if (rename(Native(from), Native(to)) != 0)
		{
			throw Failed(Marshal.GetLastPInvokeError(), from, to);
		}
	}

	public static void WithoutReplacing(string from, string to)
	{
		if (renameat2(CurrentFolder, Native(from), CurrentFolder, Native(to), NoReplace) == 0)
		{
			return;
		}

		int error = Marshal.GetLastPInvokeError();
		if (error is not (Errno.InvalidArgument or Errno.NotImplemented))
		{
			throw error == Errno.Exists ? new FileTakenException(to) : Failed(error, from, to);
		}

		if (File.Exists(to) || Directory.Exists(to))
		{
			throw new FileTakenException(to);
		}

		Rename(from, to);
	}

	private static byte[] Native(string path) => Encoding.UTF8.GetBytes($"{path}\0");

	private static Exception Failed(int error, string from, string to) => error switch
	{
		Errno.CrossDevice => new CrossDeviceException(from, to),
		Errno.NotPermitted or Errno.AccessDenied => new UnauthorizedAccessException($"kura isn't allowed to move {from} to {to}."),
		Errno.NoSuchFile => new FileNotFoundException($"There's no file at {from}.", from),
		Errno.NameTooLong => new PathTooLongException($"{to} is too long a name."),
		_ => new IOException($"Couldn't move {from} to {to}: {Marshal.GetPInvokeErrorMessage(error)}", error),
	};

	[DllImport("libc", SetLastError = true)]
	private static extern int rename(byte[] from, byte[] to);

	[DllImport("libc", SetLastError = true)]
	private static extern int renameat2(int fromFolder, byte[] from, int toFolder, byte[] to, uint flags);

	public static class Errno
	{
		public const int NotPermitted = 1;
		public const int NoSuchFile = 2;
		public const int AccessDenied = 13;
		public const int Exists = 17;
		public const int CrossDevice = 18;
		public const int InvalidArgument = 22;
		public const int NoSpace = 28;
		public const int ReadOnly = 30;
		public const int NameTooLong = 36;
		public const int NotImplemented = 38;
	}
}
