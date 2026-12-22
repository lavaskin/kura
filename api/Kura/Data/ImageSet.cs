namespace Kura.Data;

public sealed class ImageSet
{
	public int ImageSetId { get; set; }

	public List<Image> Images { get; } = [];
}
