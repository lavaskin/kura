namespace Kura.Models;

public interface IImageChoice
{
	IReadOnlyList<int>? Ids { get; }

	ImageListRequest? Matching { get; }

	int? Through { get; }
}
