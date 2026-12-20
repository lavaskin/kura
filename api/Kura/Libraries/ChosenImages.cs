using Kura.Data;
using Kura.Http;
using Kura.Models;
using Kura.Tags;

namespace Kura.Libraries;

public static class ChosenImages
{
	public static async Task<IQueryable<Image>> QueryAsync(
		LibraryDb db,
		LibraryTags tags,
		IImageChoice choice,
		string couldnt,
		CancellationToken cancellation)
	{
		if (choice.Matching is not { } matching)
		{
			var ids = ChosenIds.From(choice.Ids, couldnt);
			return db.Images.Where(i => ids.Contains(i.ImageId));
		}

		if (choice.Ids is not null)
		{
			throw RefusedException.BadRequest($"{couldnt}: choose them by their ids or by a search, not both.");
		}

		var shown = await new ImageQuery(matching).ShownAsync(db, tags, cancellation);
		return choice.Through is { } through ? shown.Where(i => i.ImageId <= through) : shown;
	}
}
