namespace Kura.Data;

public sealed class Addition
{
	public int AdditionId { get; set; }

	public required string Folder { get; set; }

	public bool Archive { get; set; }

	public bool MakeSet { get; set; }

	public int? FirstImageId { get; set; }

	public bool SetMade { get; set; }

	public int? ImageSetId { get; set; }

	public DateTime DateStarted { get; set; }

	public List<AdditionTag> Tags { get; } = [];
}
