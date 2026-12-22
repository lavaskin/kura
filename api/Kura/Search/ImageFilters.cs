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

	public static readonly Expression<Func<Image, bool>> Duplicated = i => i.Files.Count(f => !f.Missing) > 1;

	public static readonly Expression<Func<Image, bool>> DuplicateNotKept = i => i.Files.Count(f => !f.Missing) > (i.FilesKept > 1 ? i.FilesKept : 1);

	public static Expression<Func<Image, bool>> Tagged(int tagId) => i => i.Tags.Any(t => t.TagId == tagId);

	public static Expression<Func<Image, bool>> InSet(bool inSet) => inSet ? i => i.ImageSetId != null : i => i.ImageSetId == null;
}
