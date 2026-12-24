using System.Buffers.Binary;
using Kura.Data;
using NetVips;

namespace Kura.Indexing;

public sealed record MediaInfo(int Width, int Height, MediaType MediaType, double? DurationSeconds, byte[]? PerceptualHash = null);

public sealed record FileReading(DiskFile File, FileHashes? Hashes, MediaInfo? Media, FileProblem? Problem);

public class MediaReader
{
	private const double VideoThumbnailAt = 0.1;

	private readonly Ffmpeg _ffmpeg;
	private readonly ILogger<MediaReader> _logger;

	static MediaReader()
	{
		Cache.Max = 0;
		Cache.MaxFiles = 0;
		Cache.MaxMem = 0;
		NetVips.NetVips.Concurrency = 1;
	}

	public MediaReader(Ffmpeg ffmpeg, ILogger<MediaReader> logger)
	{
		_ffmpeg = ffmpeg;
		_logger = logger;
	}

	public virtual FileReading Read(string root, DiskFile file, Thumbnails thumbnails, Func<string, bool> isKnown)
	{
		string path = Path.Combine(root, file.Path);
		try
		{
			if (file.Size == 0)
			{
				return Unreadable(file, FileProblem.Empty);
			}

			var hashes = Hashes.Of(path);
			if (isKnown(hashes.Sha256) && thumbnails.Exists(hashes.Sha256))
			{
				return new FileReading(file, hashes, null, null);
			}

			var media = IndexableFiles.KindOf(path) switch
			{
				FileKind.Video => ReadVideo(path, hashes.Sha256, thumbnails),
				FileKind.Bitmap => ReadBitmap(path, hashes.Sha256, thumbnails),
				_ when IsAvifSequence(path) => ReadAvifSequence(path, hashes.Sha256, thumbnails),
				_ => ReadImage(path, hashes.Sha256, thumbnails),
			};
			return new FileReading(file, hashes, media with { PerceptualHash = HashOf(thumbnails, hashes.Sha256) }, null);
		}
		catch (UnreadableException e)
		{
			_logger.LogInformation("Couldn't read {Path}: {Detail}", path, e.Message);
			return Unreadable(file, e.Problem);
		}
		catch (VipsException e)
		{
			_logger.LogInformation("Couldn't read {Path}: {Detail}", path, e.Message.Trim());
			return Unreadable(file, FileProblem.CutOffOrCorrupt);
		}
		catch (UnauthorizedAccessException)
		{
			return Unreadable(file, FileProblem.NotAllowed);
		}
		catch (IOException e)
		{
			_logger.LogInformation("Couldn't read {Path}: {Detail}", path, e.Message);
			return Unreadable(file, FileProblem.DiskError);
		}
		catch (Exception e)
		{
			_logger.LogError(e, "Couldn't read {Path}", path);
			return Unreadable(file, FileProblem.Unexpected);
		}
	}

	public byte[] HashOf(Thumbnails thumbnails, string sha256)
	{
		try
		{
			return PerceptualHashes.OfFile(thumbnails.PathOf(sha256));
		}
		catch (Exception e) when (e is VipsException or IOException or UnauthorizedAccessException)
		{
			_logger.LogInformation("Couldn't read the thumbnail {Path} to compare it with others: {Detail}", thumbnails.PathOf(sha256), e.Message.Trim());
			return PerceptualHashes.Featureless();
		}
	}

	private static FileReading Unreadable(DiskFile file, FileProblem problem) => new(file, null, null, problem);

	private static MediaInfo ReadImage(string path, string sha256, Thumbnails thumbnails)
	{
		int width, height, pages;
		using (var header = NetVips.Image.NewFromFile(path, access: Enums.Access.Sequential))
		{
			bool turned = header.Contains("orientation") && (int)header.Get("orientation") >= 5;
			width = turned ? header.Height : header.Width;
			height = turned ? header.Width : header.Height;
			pages = header.Contains("n-pages") ? (int)header.Get("n-pages") : 1;
		}

		using var thumbnail = NetVips.Image.Thumbnail(path, Thumbnails.Size, height: Thumbnails.Size, size: Enums.Size.Down, failOn: Enums.FailOn.Truncated);
		thumbnails.Save(sha256, thumbnail);
		return new MediaInfo(width, height, pages > 1 ? MediaType.Animation : MediaType.Image, null);
	}

	private MediaInfo ReadBitmap(string path, string sha256, Thumbnails thumbnails)
	{
		byte[] png = _ffmpeg.Frame(path);
		using var image = NetVips.Image.NewFromBuffer(png);
		using var thumbnail = image.ThumbnailImage(Thumbnails.Size, height: Thumbnails.Size, size: Enums.Size.Down);
		thumbnails.Save(sha256, thumbnail);
		return new MediaInfo(image.Width, image.Height, MediaType.Image, null);
	}

	private MediaInfo ReadVideo(string path, string sha256, Thumbnails thumbnails)
	{
		var video = _ffmpeg.Probe(path);
		SaveFrame(path, (video.DurationSeconds ?? 0) * VideoThumbnailAt, sha256, thumbnails);
		return new MediaInfo(video.Width, video.Height, MediaType.Video, video.DurationSeconds);
	}

	private MediaInfo ReadAvifSequence(string path, string sha256, Thumbnails thumbnails)
	{
		var animation = _ffmpeg.Probe(path);
		SaveFrame(path, 0, sha256, thumbnails);
		return new MediaInfo(animation.Width, animation.Height, MediaType.Animation, null);
	}

	private void SaveFrame(string path, double atSeconds, string sha256, Thumbnails thumbnails)
	{
		byte[] frame = _ffmpeg.Frame(path, atSeconds);
		using var thumbnail = NetVips.Image.ThumbnailBuffer(frame, Thumbnails.Size, height: Thumbnails.Size, size: Enums.Size.Down);
		thumbnails.Save(sha256, thumbnail);
	}

	private static bool IsAvifSequence(string path)
	{
		if (!Path.GetExtension(path).Equals(".avif", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}

		Span<byte> header = stackalloc byte[64];
		using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
		{
			header = header[..stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false)];
		}

		if (header.Length < 16 || !header[4..8].SequenceEqual("ftyp"u8))
		{
			return false;
		}

		int brandsEnd = Math.Min(BinaryPrimitives.ReadInt32BigEndian(header), header.Length);
		for (int brand = 8; brand + 4 <= brandsEnd; brand += brand == 8 ? 8 : 4)
		{
			if (header.Slice(brand, 4).SequenceEqual("avis"u8))
			{
				return true;
			}
		}

		return false;
	}
}
