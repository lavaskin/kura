using Kura.Data;

namespace Kura.Libraries;

public sealed record TrashedFile(string Path, long Size, DateTime DateModified, string Trashed);

public sealed record GivenTag(int TagId, TagSource Source);

public sealed record TrashedSet(int Id, IReadOnlyList<int> ImageIds);

public sealed record TrashedImage(
	Image Image,
	IReadOnlyList<TrashedFile> Files,
	IReadOnlyList<GivenTag> Tags,
	DateTime? DeletedBeforeAt,
	byte[]? Thumbnail,
	TrashedSet? Set = null,
	DanbooruLookup? Lookup = null,
	IReadOnlyList<Suggestion>? Suggestions = null);

public sealed class RecentlyDeleted
{
	public const int Kept = 200;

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
