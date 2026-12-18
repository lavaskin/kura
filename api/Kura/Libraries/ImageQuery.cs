using System.Globalization;
using System.Linq.Expressions;
using Kura.Data;
using Kura.Models;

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

public sealed record ImageRow(
	int Id,
	string Sha256,
	string Md5,
	long Size,
	int Width,
	int Height,
	MediaType MediaType,
	double? DurationSeconds,
	bool Archived,
	bool DeletedBefore,
	DateTime DateAdded,
	DateTime? Modified,
	string Path,
	int FileCount)
{
	public static readonly Expression<Func<Image, ImageRow>> FromImage = i => new ImageRow(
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
		i.DateAdded,
		i.Files.Where(f => !f.Missing).Max(f => (DateTime?)f.DateModified),
		i.Files.Where(f => !f.Missing).OrderBy(f => f.FileId).Select(f => f.Path).First(),
		i.Files.Count(f => !f.Missing));

	public ImageResponse ToResponse() => new(
		Id,
		Sha256,
		Md5,
		Size,
		Width,
		Height,
		MediaType,
		DurationSeconds,
		Archived,
		DeletedBefore,
		DateTime.SpecifyKind(DateAdded, DateTimeKind.Utc),
		DateTime.SpecifyKind(Modified ?? default, DateTimeKind.Utc),
		System.IO.Path.GetFileName(Path),
		FileCount);
}

public sealed class ImageQuery
{
	private readonly ImageSort _sort;
	private readonly int _seed;
	private readonly MediaType[] _media;
	private readonly bool? _archived;
	private readonly SortKey _key;

	public ImageQuery(ImageListRequest request)
	{
		_sort = request.Sort ?? ImageSort.Newest;
		_seed = request.Seed ?? 0;
		_media = request.Media?.Distinct().ToArray() ?? [];
		_archived = request.Archived;
		int seed = _seed;
		_key = _sort switch
		{
			ImageSort.Oldest => new SortKey<int>(i => i.ImageId, descending: false, key => (int)key),
			ImageSort.Modified => new SortKey<DateTime?>(
				i => i.Files.Where(f => !f.Missing).Max(f => (DateTime?)f.DateModified),
				descending: true,
				key => new DateTime(key)),
			ImageSort.Size => new SortKey<long>(i => i.Size, descending: true, key => key),
			ImageSort.Resolution => new SortKey<long>(i => (long)i.Width * i.Height, descending: true, key => key),
			ImageSort.Random => new SortKey<long>(i => LibraryDb.Shuffle(i.ImageId, seed), descending: false, key => key),
			_ => new SortKey<int>(i => i.ImageId, descending: true, key => (int)key),
		};
	}

	public IQueryable<Image> Shown(IQueryable<Image> images)
	{
		var shown = images.Where(i => i.Files.Any(f => !f.Missing));
		if (_media.Length > 0)
		{
			var media = _media;
			shown = shown.Where(i => media.Contains(i.MediaType));
		}

		if (_archived is { } archived)
		{
			shown = shown.Where(i => i.Archived == archived);
		}

		return shown;
	}

	public IQueryable<Image> InOrder(IQueryable<Image> images, bool backwards = false) =>
		_key.InOrder(images, backwards);

	public IQueryable<Image> Past(IQueryable<Image> images, ImagePosition position, bool backwards = false) =>
		_key.Past(images, position, backwards);

	public ImagePosition PositionOf(ImageRow row) => new(
		_sort switch
		{
			ImageSort.Modified => (row.Modified ?? default).Ticks,
			ImageSort.Size => row.Size,
			ImageSort.Resolution => (long)row.Width * row.Height,
			ImageSort.Random => LibraryDb.Shuffle(row.Id, _seed),
			_ => row.Id,
		},
		row.Id);

	private abstract class SortKey
	{
		public abstract IQueryable<Image> InOrder(IQueryable<Image> images, bool backwards);

		public abstract IQueryable<Image> Past(IQueryable<Image> images, ImagePosition position, bool backwards);
	}

	private sealed class SortKey<TKey>(Expression<Func<Image, TKey>> key, bool descending, Func<long, TKey> fromPosition) : SortKey
	{
		public override IQueryable<Image> InOrder(IQueryable<Image> images, bool backwards) => descending != backwards
			? images.OrderByDescending(key).ThenByDescending(i => i.ImageId)
			: images.OrderBy(key).ThenBy(i => i.ImageId);

		public override IQueryable<Image> Past(IQueryable<Image> images, ImagePosition position, bool backwards)
		{
			var image = key.Parameters[0];
			var value = Captured(fromPosition(position.Key));
			var id = Expression.Property(image, nameof(Image.ImageId));
			Func<Expression, Expression, BinaryExpression> beyond = descending != backwards ? Expression.LessThan : Expression.GreaterThan;
			var past = Expression.OrElse(
				beyond(key.Body, value),
				Expression.AndAlso(Expression.Equal(key.Body, value), beyond(id, Captured(position.Id))));
			return images.Where(Expression.Lambda<Func<Image, bool>>(past, image));
		}

		private static MemberExpression Captured<T>(T value) =>
			Expression.Property(Expression.Constant(new Box<T>(value)), nameof(Box<T>.Value));
	}

	private sealed record Box<T>(T Value);
}
