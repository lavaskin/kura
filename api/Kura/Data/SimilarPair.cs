namespace Kura.Data;

public sealed class SimilarPair
{
	public int ImageId { get; set; }

	public Image? Image { get; set; }

	public int OtherImageId { get; set; }

	public Image? Other { get; set; }

	public int Distance { get; set; }
}
