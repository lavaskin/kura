using Kura.Data;
using NetVips;

namespace Kura.Indexing;

public sealed record MediaInfo(int Width, int Height, MediaType MediaType, double? DurationSeconds);

public sealed record FileReading(DiskFile File, FileHashes? Hashes, MediaInfo? Media, string? Problem, bool ProblemInFile = false);

public sealed class MediaReader
{
	private const double VideoThumbnailAt = 0.1;
	private const string Empty = "The file is empty.";
	private const string NotAllowed = "kura isn't allowed to read the file.";
	private const string DiskError = "The file couldn't be read from the disk.";
	private const string Unexpected = "Something went wrong in kura while reading the file.";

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

	public FileReading Read(string root, DiskFile file, Thumbnails thumbnails, Func<string, bool> isKnown)
	{
		string path = Path.Combine(root, file.Path);
		try
		{
			if (file.Size == 0)
			{
				return Unreadable(file, Empty, inFile: true);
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
				_ => ReadImage(path, hashes.Sha256, thumbnails),
			};
			return new FileReading(file, hashes, media, null);
		}
		catch (UnreadableException e)
		{
			_logger.LogInformation("Couldn't read {Path}: {Detail}", path, e.Message);
			return Unreadable(file, e.Reason, e.InFile);
		}
		catch (VipsException e)
		{
			_logger.LogInformation("Couldn't read {Path}: {Detail}", path, e.Message.Trim());
			return Unreadable(file, UnreadableException.CutOffOrCorrupt, inFile: true);
		}
		catch (UnauthorizedAccessException)
		{
			return Unreadable(file, NotAllowed, inFile: false);
		}
		catch (IOException e)
		{
			_logger.LogInformation("Couldn't read {Path}: {Detail}", path, e.Message);
			return Unreadable(file, DiskError, inFile: false);
		}
		catch (Exception e)
		{
			_logger.LogError(e, "Couldn't read {Path}", path);
			return Unreadable(file, Unexpected, inFile: false);
		}
	}

	private static FileReading Unreadable(DiskFile file, string reason, bool inFile) => new(file, null, null, reason, inFile);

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
		byte[] frame = _ffmpeg.Frame(path, (video.DurationSeconds ?? 0) * VideoThumbnailAt);
		using var thumbnail = NetVips.Image.ThumbnailBuffer(frame, Thumbnails.Size, height: Thumbnails.Size, size: Enums.Size.Down);
		thumbnails.Save(sha256, thumbnail);
		return new MediaInfo(video.Width, video.Height, MediaType.Video, video.DurationSeconds);
	}
}
