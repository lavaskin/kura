namespace Kura.Data;

public sealed class Addition
{
	public int AdditionId { get; set; }

	public required string Folder { get; set; }

	public bool Archive { get; set; }

	public DateTime DateStarted { get; set; }

	public List<AdditionTag> Tags { get; } = [];
}
