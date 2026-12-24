namespace Kura.Data;

public sealed class DanbooruLookup
{
	public int ImageId { get; set; }

	public Image? Image { get; set; }

	public DateTime DateLookedUp { get; set; }

	public int? PostId { get; set; }

	public string? Source { get; set; }

	public Rating Rating { get; set; }

	public bool RatingDismissed { get; set; }
}
