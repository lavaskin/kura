using System.Runtime.InteropServices;

namespace Kura.Indexing;

public static class Malloc
{
	public static void Trim()
	{
		if (OperatingSystem.IsLinux())
		{
			_ = malloc_trim(0);
		}
	}

	[DllImport("libc")]
	private static extern int malloc_trim(nuint pad);
}
