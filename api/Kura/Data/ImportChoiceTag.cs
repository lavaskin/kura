namespace Kura.Data;

public sealed class ImportChoiceTag
{
	public int ImportChoiceId { get; set; }

	public ImportChoice? Choice { get; set; }

	public int TagId { get; set; }

	public Tag? Tag { get; set; }
}
