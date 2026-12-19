using System.Linq.Expressions;
using Kura.Data;

namespace Kura.Search;

public static class ImageFilters
{
	public static readonly Expression<Func<Image, bool>> Safe = i => i.Rating != Rating.Questionable && i.Rating != Rating.Explicit;

	public static Expression<Func<Image, bool>> OfTypes(IEnumerable<MediaType> types)
	{
		var listed = types.ToArray();
		return i => listed.Contains(i.MediaType);
	}

	public static Expression<Func<Image, bool>> Archived(bool archived) => i => i.Archived == archived;

	public static Expression<Func<Image, bool>> Tagged(int tagId) => i => i.Tags.Any(t => t.TagId == tagId);
}
