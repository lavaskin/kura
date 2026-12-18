namespace Kura.Data;

public sealed class TagImplication
{
	public int TagId { get; set; }

	public Tag? Tag { get; set; }

	public int ImpliedTagId { get; set; }

	public Tag? ImpliedTag { get; set; }
}
