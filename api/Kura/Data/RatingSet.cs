namespace Kura.Data;

[Flags]
public enum RatingSet
{
	None = 0,
	General = 1,
	Sensitive = 2,
	Questionable = 4,
	Explicit = 8,
}
