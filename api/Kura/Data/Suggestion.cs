namespace Kura.Data;

public sealed class Suggestion
{
	public int ImageId { get; set; }

	public Image? Image { get; set; }

	public int SuggestedTagId { get; set; }

	public SuggestedTag? SuggestedTag { get; set; }

	public bool Dismissed { get; set; }
}
