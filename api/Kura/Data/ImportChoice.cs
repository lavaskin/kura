namespace Kura.Data;

public sealed class ImportChoice
{
	public int ImportChoiceId { get; set; }

	public ImportChoiceKind Kind { get; set; }

	public string Key { get; set; } = "";

	public bool Same { get; set; }

	public RatingSet Ratings { get; set; }

	public bool Inbox { get; set; }

	public List<ImportChoiceTag> Tags { get; } = [];
}
