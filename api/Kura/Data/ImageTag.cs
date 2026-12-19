namespace Kura.Data;

public sealed class ImageTag
{
	public int ImageId { get; set; }

	public Image? Image { get; set; }

	public int TagId { get; set; }

	public Tag? Tag { get; set; }

	public TagSource? Source { get; set; }

	public bool Implied { get; set; }
}
