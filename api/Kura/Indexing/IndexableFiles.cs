namespace Kura.Indexing;

public enum FileKind
{
	Image,
	Bitmap,
	Video,
}

public static class IndexableFiles
{
	public const string Described = "kura reads pictures and animations in PNG, JPEG, WebP, GIF, AVIF and BMP, and videos in MP4, WebM, MOV and MKV.";

	private static readonly Dictionary<string, FileKind> Kinds = new(StringComparer.OrdinalIgnoreCase)
	{
		[".png"] = FileKind.Image,
		[".jpg"] = FileKind.Image,
		[".jpeg"] = FileKind.Image,
		[".webp"] = FileKind.Image,
		[".gif"] = FileKind.Image,
		[".avif"] = FileKind.Image,
		[".bmp"] = FileKind.Bitmap,
		[".mp4"] = FileKind.Video,
		[".webm"] = FileKind.Video,
		[".mov"] = FileKind.Video,
		[".mkv"] = FileKind.Video,
	};

	public static IEnumerable<string> Extensions => Kinds.Keys;

	public static FileKind? KindOf(string path) =>
		Kinds.TryGetValue(Path.GetExtension(path), out var kind) ? kind : null;

	public static bool IsHidden(ReadOnlySpan<char> name) => name.Length > 0 && name[0] == '.';

	public static bool IsHiddenPath(string relativePath) =>
		relativePath.Split('/').Any(segment => IsHidden(segment));
}
