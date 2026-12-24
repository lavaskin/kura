using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Extensions.Options;

namespace Kura.Desktop;

public sealed class NoTrashException(string mountPoint, Exception inner)
	: IOException($"there's no trash kura can use on {mountPoint}", inner);

public class Trash(IOptions<KuraOptions> options, TimeProvider time)
{
	private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
	private const string InfoExtension = ".trashinfo";
	private const int MaxFileNameBytes = 255;
	private static readonly int MaxEntryBytes = MaxFileNameBytes - Encoding.UTF8.GetByteCount(InfoExtension);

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
		string infoFile = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(trashed)!)!, "info", $"{Path.GetFileName(trashed)}{InfoExtension}");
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
			string name = EntryName(Path.GetFileName(file), copy);
			string infoFile = Path.Combine(info, $"{name}{InfoExtension}");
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

	internal static string EntryName(string fileName, int copy)
	{
		string stem = Path.GetFileNameWithoutExtension(fileName);
		string extension = Path.GetExtension(fileName);
		string suffix = copy == 1 ? "" : $".{copy}";
		string candidate = copy == 1 ? fileName : $"{stem}{suffix}{extension}";
		if (Encoding.UTF8.GetByteCount(candidate) <= MaxEntryBytes)
		{
			return candidate;
		}

		int budget = MaxEntryBytes - Encoding.UTF8.GetByteCount(suffix);
		int extensionBytes = Encoding.UTF8.GetByteCount(extension);
		if (stem.Length > 0 && extensionBytes < budget)
		{
			string shortened = TruncateUtf8(stem, budget - extensionBytes);
			if (shortened.Length > 0)
			{
				return $"{shortened}{suffix}{extension}";
			}
		}

		return $"{TruncateUtf8(fileName, budget)}{suffix}";
	}

	private static string TruncateUtf8(string text, int maxBytes)
	{
		if (Encoding.UTF8.GetByteCount(text) <= maxBytes)
		{
			return text;
		}

		int chars = 0;
		int bytes = 0;
		foreach (var rune in text.EnumerateRunes())
		{
			int size = rune.Utf8SequenceLength;
			if (bytes + size > maxBytes)
			{
				break;
			}

			bytes += size;
			chars += rune.Utf16SequenceLength;
		}

		return text[..chars];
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
