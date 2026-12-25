using System.Globalization;
using System.Linq.Expressions;
using Kura.Data;
using Kura.Models;
using Kura.Search;
using Kura.Tags;

namespace Kura.Libraries;

public sealed record ImagePosition(long Key, int Id)
{
	public string Token => string.Create(CultureInfo.InvariantCulture, $"{Key}:{Id}");

	public static ImagePosition? Parse(string token)
	{
		string[] parts = token.Split(':');
		return parts.Length == 2
			&& long.TryParse(parts[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long key)
			&& int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int id)
				? new ImagePosition(key, id)
				: null;
	}
}

public sealed record UnfoldedPosition(long Key, int TileId, int SetPosition)
{
	public ImagePosition Tile => new(Key, TileId);

	public string Token => string.Create(CultureInfo.InvariantCulture, $"{Key}:{TileId}:{SetPosition}");

	public static UnfoldedPosition? Parse(string token)
	{
		string[] parts = token.Split(':');
		return parts.Length == 3
			&& long.TryParse(parts[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long key)
			&& int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int tileId)
			&& int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int setPosition)
				? new UnfoldedPosition(key, tileId, setPosition)
				: null;
	}
}

public sealed record PlacedImage(ImageResponse Image, int? SetId, int? SetPosition);

public sealed record FoldedMember(FoldedImageResponse Image, int? SetId);

public sealed class ImageQuery
{
	public static readonly Expression<Func<Image, ImageResponse>> Response = i => new ImageResponse(
		i.ImageId,
		i.Sha256,
		i.Md5,
		i.Size,
		i.Width,
		i.Height,
		i.MediaType,
		i.DurationSeconds,
		i.Archived,
		i.DeletedBefore,
		i.Rating,
		DateTime.SpecifyKind(i.DateAdded, DateTimeKind.Utc),
		DateTime.SpecifyKind(i.Files.Where(f => !f.Missing).Max(f => (DateTime?)f.DateModified) ?? default, DateTimeKind.Utc),
		Path.GetFileName(i.Files.Where(f => !f.Missing).OrderBy(f => f.FileId).Select(f => f.Path).First()),
		i.Files.Count(f => !f.Missing),
		i.Tags.Count(),
		null);

	public static readonly Expression<Func<Image, PlacedImage>> Placed = Expression.Lambda<Func<Image, PlacedImage>>(
		Expression.New(
			typeof(PlacedImage).GetConstructors().Single(),
			Response.Body,
			Expression.Property(Response.Parameters[0], nameof(Image.ImageSetId)),
			Expression.Property(Response.Parameters[0], nameof(Image.SetPosition))),
		Response.Parameters[0]);

	public static readonly Expression<Func<Image, FoldedMember>> FoldedMember = Expression.Lambda<Func<Image, FoldedMember>>(
		Expression.New(
			typeof(FoldedMember).GetConstructors().Single(),
			Expression.New(
				typeof(FoldedImageResponse).GetConstructors().Single(),
				ResponseValue(nameof(ImageResponse.Id)),
				ResponseValue(nameof(ImageResponse.Sha256)),
				ResponseValue(nameof(ImageResponse.FileName))),
			Expression.Property(Response.Parameters[0], nameof(Image.ImageSetId))),
		Response.Parameters[0]);

	private readonly MediaType[] _media;
	private readonly bool? _archived;
	private readonly int? _tag;
	private readonly SearchQuery _search;
	private readonly bool _safe;
	private readonly SortKey _key;

	public ImageQuery(ImageListRequest request)
	{
		_media = request.Media?.Distinct().ToArray() ?? [];
		_archived = request.Archived;
		_tag = request.Tag;
		_search = SearchParser.Parse(request.Search);
		_safe = request.Safe;
		int seed = request.Seed ?? 0;
		_key = (_search.Order ?? request.Sort ?? ImageSort.Newest) switch
		{
			ImageSort.Oldest => new SortKey<int>(i => i.ImageId, descending: false, image => image.Id, key => checked((int)key)),
			ImageSort.Modified => new SortKey<DateTime?>(
				i => i.Files.Where(f => !f.Missing).Max(f => (DateTime?)f.DateModified),
				descending: true,
				image => image.Modified.Ticks,
				key => new DateTime(key)),
			ImageSort.Size => new SortKey<long>(i => i.Size, descending: true, image => image.Size, key => key),
			ImageSort.Resolution => new SortKey<long>(
				i => (long)i.Width * i.Height,
				descending: true,
				image => (long)image.Width * image.Height,
				key => key),
			ImageSort.Random => new SortKey<long>(
				i => LibraryDb.Shuffle(i.ImageId, seed),
				descending: false,
				image => LibraryDb.Shuffle(image.Id, seed),
				key => key),
			ImageSort.TagCount => new SortKey<int>(i => i.Tags.Count(), descending: true, image => image.TagCount, key => checked((int)key)),
			_ => new SortKey<int>(i => i.ImageId, descending: true, image => image.Id, key => checked((int)key)),
		};
	}

	public async Task<IQueryable<Image>> ShownAsync(LibraryDb db, LibraryTags tags, CancellationToken cancellation)
	{
		var shown = db.Images.Where(i => i.Files.Any(f => !f.Missing));
		if (_media.Length > 0)
		{
			shown = shown.Where(ImageFilters.OfTypes(_media));
		}

		if (_archived is { } archived)
		{
			shown = shown.Where(ImageFilters.Archived(archived));
		}

		if (_tag is { } tag)
		{
			shown = shown.Where(ImageFilters.Tagged(tag));
		}

		foreach (var matches in await new SearchFilter(db, tags).PredicatesAsync(_search, _safe, cancellation))
		{
			shown = shown.Where(matches);
		}

		return shown;
	}

	public static IQueryable<Image> Folded(IQueryable<Image> shown) =>
		shown.Where(i => i.ImageSetId == null || !shown.Any(other => other.ImageSetId == i.ImageSetId && other.SetPosition < i.SetPosition));

	public ImagePosition? Read(string cursor) =>
		ImagePosition.Parse(cursor) is { } position && _key.Reads(position.Key) ? position : null;

	public UnfoldedPosition? ReadUnfolded(string cursor) =>
		UnfoldedPosition.Parse(cursor) is { } position && _key.Reads(position.Key) ? position : null;

	public IQueryable<Image> InOrder(IQueryable<Image> images, bool backwards = false) =>
		_key.InOrder(images, backwards);

	public IQueryable<Image> Past(IQueryable<Image> images, ImagePosition position, bool backwards = false) =>
		_key.Past(images, position, backwards);

	public ImagePosition PositionOf(ImageResponse image) => new(_key.PositionOf(image), image.Id);

	private abstract class SortKey
	{
		public abstract IQueryable<Image> InOrder(IQueryable<Image> images, bool backwards);

		public abstract IQueryable<Image> Past(IQueryable<Image> images, ImagePosition position, bool backwards);

		public abstract long PositionOf(ImageResponse image);

		public abstract bool Reads(long position);
	}

	private sealed class SortKey<TKey>(
		Expression<Func<Image, TKey>> key,
		bool descending,
		Func<ImageResponse, long> toPosition,
		Func<long, TKey> fromPosition) : SortKey
	{
		public override IQueryable<Image> InOrder(IQueryable<Image> images, bool backwards) => descending != backwards
			? images.OrderByDescending(key).ThenByDescending(i => i.ImageId)
			: images.OrderBy(key).ThenBy(i => i.ImageId);

		public override IQueryable<Image> Past(IQueryable<Image> images, ImagePosition position, bool backwards)
		{
			var image = key.Parameters[0];
			var value = Predicates.Captured(fromPosition(position.Key));
			var id = Expression.Property(image, nameof(Image.ImageId));
			Func<Expression, Expression, BinaryExpression> beyond = descending != backwards ? Expression.LessThan : Expression.GreaterThan;
			var past = Expression.OrElse(
				beyond(key.Body, value),
				Expression.AndAlso(Expression.Equal(key.Body, value), beyond(id, Predicates.Captured(position.Id))));
			return images.Where(Expression.Lambda<Func<Image, bool>>(past, image));
		}

		public override long PositionOf(ImageResponse image) => toPosition(image);

		public override bool Reads(long position)
		{
			try
			{
				_ = fromPosition(position);
				return true;
			}
			catch (Exception e) when (e is ArgumentOutOfRangeException or OverflowException)
			{
				return false;
			}
		}
	}

	private static Expression ResponseValue(string name)
	{
		var response = (NewExpression)Response.Body;
		return response.Arguments[response.Constructor!.GetParameters().Single(p => p.Name == name).Position];
	}
}
