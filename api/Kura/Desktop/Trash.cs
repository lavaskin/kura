using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Extensions.Options;

namespace Kura.Desktop;

public sealed class NoTrashException(string mountPoint, Exception inner)
	: IOException($"there's no trash kura can use on {mountPoint}", inner);

public class Trash(IOptions<KuraOptions> options, TimeProvider time)
{
	private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

	public virtual string Send(string path)
	{
		if (OperatingSystem.IsWindows())
		{
			throw new PlatformNotSupportedException("kura's trash is the freedesktop one.");
		}

		string file = Path.Combine(FolderPaths.Real(Path.GetDirectoryName(Path.GetFullPath(path))!), Path.GetFileName(path));
		if (!File.Exists(file))
		{
			throw new FileNotFoundException($"There's no file at {file}.", file);
		}

		string home = options.Value.TrashFolderOrDefault();
		Prepare(home);
		string? mountPoint = Mounts.MountPointOf(Path.GetDirectoryName(file)!);
		if (mountPoint is null || mountPoint == Mounts.MountPointOf(home))
		{
			try
			{
				return MoveInto(home, file, file);
			}
			catch (CrossDeviceException e)
			{
				throw new NoTrashException(mountPoint ?? Path.GetDirectoryName(file)!, e);
			}
		}

		IOException? unusable = null;
		foreach (string trash in TrashesOn(mountPoint))
		{
			try
			{
				Prepare(trash);
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException)
			{
				unusable = new IOException(e.Message, e);
				continue;
			}

			try
			{
				return MoveInto(trash, file, Path.GetRelativePath(mountPoint, file));
			}
			catch (CrossDeviceException e)
			{
				unusable = e;
			}
		}

		throw new NoTrashException(mountPoint, unusable!);
	}

	public bool Restore(string trashed, string path)
	{
		if (OperatingSystem.IsWindows())
		{
			throw new PlatformNotSupportedException("kura's trash is the freedesktop one.");
		}

		if (!File.Exists(trashed))
		{
			throw new FileNotFoundException($"There's no file at {trashed}.", trashed);
		}

		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		Renames.WithoutReplacing(trashed, path);
		string infoFile = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(trashed)!)!, "info", $"{Path.GetFileName(trashed)}.trashinfo");
		try
		{
			File.Delete(infoFile);
			return true;
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			return false;
		}
	}

	[UnsupportedOSPlatform("windows")]
	private static IEnumerable<string> TrashesOn(string mountPoint)
	{
		string uid = getuid().ToString(CultureInfo.InvariantCulture);
		var shared = new DirectoryInfo(Path.Combine(mountPoint, ".Trash"));
		if (shared.Exists && shared.LinkTarget is null && shared.UnixFileMode.HasFlag(UnixFileMode.StickyBit))
		{
			yield return Path.Combine(shared.FullName, uid);
		}

		yield return Path.Combine(mountPoint, $".Trash-{uid}");
	}

	[UnsupportedOSPlatform("windows")]
	private static void Prepare(string trash)
	{
		Directory.CreateDirectory(Path.Combine(trash, "files"), Private);
		Directory.CreateDirectory(Path.Combine(trash, "info"), Private);
	}

	private string MoveInto(string trash, string file, string originalPath)
	{
		string files = Path.Combine(trash, "files");
		string info = Path.Combine(trash, "info");
		string contents = string.Create(CultureInfo.InvariantCulture, $"""
			[Trash Info]
			Path={FolderPaths.UriEscaped(originalPath)}
			DeletionDate={time.GetLocalNow():yyyy-MM-ddTHH:mm:ss}

			""");
		for (int copy = 1; ; copy++)
		{
			string name = copy == 1
				? Path.GetFileName(file)
				: $"{Path.GetFileNameWithoutExtension(file)}.{copy}{Path.GetExtension(file)}";
			string infoFile = Path.Combine(info, $"{name}.trashinfo");
			if (File.Exists(Path.Combine(files, name)) || !TryCreate(infoFile, contents))
			{
				continue;
			}

			string trashed = Path.Combine(files, name);
			try
			{
				Renames.Rename(file, trashed);
				return trashed;
			}
			catch
			{
				File.Delete(infoFile);
				throw;
			}
		}
	}

	private static bool TryCreate(string path, string contents)
	{
		FileStream stream;
		try
		{
			stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
		}
		catch (IOException) when (File.Exists(path))
		{
			return false;
		}

		using (stream)
		using (var writer = new StreamWriter(stream))
		{
			writer.Write(contents);
		}

		return true;
	}

	[DllImport("libc")]
	private static extern uint getuid();
}
