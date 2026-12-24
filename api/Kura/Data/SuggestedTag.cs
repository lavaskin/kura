namespace Kura.Data;

public sealed class SuggestedTag
{
	public int SuggestedTagId { get; set; }

	public required string Name { get; set; }

	public SuggestedCategory Category { get; set; }
}
