namespace Kura.Data;

public sealed class LibraryFile
{
	public int FileId { get; set; }

	public int? ImageId { get; set; }

	public Image? Image { get; set; }

	public required string Path { get; set; }

	public long Size { get; set; }

	public DateTime DateModified { get; set; }

	public bool Missing { get; set; }

	public string? Problem { get; set; }

	public bool ProblemInFile { get; set; }
}
