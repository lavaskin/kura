using Kura.Data;

namespace Kura.Libraries;

public sealed record TrashedFile(string Path, long Size, DateTime DateModified, string Trashed);

public sealed record GivenTag(int TagId, TagSource Source);

public sealed record TrashedImage(
	Image Image,
	IReadOnlyList<TrashedFile> Files,
	IReadOnlyList<GivenTag> Tags,
	DateTime? DeletedBeforeAt,
	byte[]? Thumbnail)
{
	public static Image Copy(Image image) => new()
	{
		ImageId = image.ImageId,
		Sha256 = image.Sha256,
		Md5 = image.Md5,
		Size = image.Size,
		Width = image.Width,
		Height = image.Height,
		MediaType = image.MediaType,
		DurationSeconds = image.DurationSeconds,
		Archived = image.Archived,
		DeletedBefore = image.DeletedBefore,
		Rating = image.Rating,
		DateAdded = image.DateAdded,
	};
}

public sealed class RecentlyDeleted
{
	private const int Kept = 200;

	private readonly Lock _lock = new();
	private readonly LinkedList<TrashedImage> _order = new();
	private readonly Dictionary<int, LinkedListNode<TrashedImage>> _byId = [];

	public void Remember(TrashedImage trashed)
	{
		lock (_lock)
		{
			Forget(trashed.Image.ImageId);
			_byId[trashed.Image.ImageId] = _order.AddLast(trashed);
			while (_order.Count > Kept)
			{
				_byId.Remove(_order.First!.Value.Image.ImageId);
				_order.RemoveFirst();
			}
		}
	}

	public TrashedImage? Find(int imageId)
	{
		lock (_lock)
		{
			return _byId.GetValueOrDefault(imageId)?.Value;
		}
	}

	public void Forget(int imageId)
	{
		lock (_lock)
		{
			if (_byId.Remove(imageId, out var node))
			{
				_order.Remove(node);
			}
		}
	}
}
