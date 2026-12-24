namespace Kura.Data;

public sealed class Image
{
	public int ImageId { get; set; }

	public required string Sha256 { get; set; }

	public required string Md5 { get; set; }

	public long Size { get; set; }

	public int Width { get; set; }

	public int Height { get; set; }

	public MediaType MediaType { get; set; }

	public double? DurationSeconds { get; set; }

	public bool Archived { get; set; }

	public bool DeletedBefore { get; set; }

	public Rating Rating { get; set; }

	public string? Source { get; set; }

	public DateTime DateAdded { get; set; }

	public int FilesKept { get; set; }

	public int? ImageSetId { get; set; }

	public int? SetPosition { get; set; }

	public byte[]? PerceptualHash { get; set; }

	public bool SimilarChecked { get; set; }

	public ImageSet? Set { get; set; }

	public List<LibraryFile> Files { get; } = [];

	public List<ImageTag> Tags { get; } = [];

	public List<Suggestion> Suggestions { get; } = [];

	public DanbooruLookup? Lookup { get; set; }
}
