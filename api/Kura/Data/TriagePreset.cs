namespace Kura.Data;

public sealed class TriagePreset
{
	public int Key { get; set; }

	public int TagId { get; set; }

	public Tag? Tag { get; set; }
}
