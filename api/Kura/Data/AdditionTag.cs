namespace Kura.Data;

public sealed class AdditionTag
{
	public int AdditionId { get; set; }

	public Addition? Addition { get; set; }

	public int TagId { get; set; }

	public Tag? Tag { get; set; }
}
