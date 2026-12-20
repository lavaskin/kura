namespace Kura.Folders;

public sealed record UnmovedFile(int FileId, int ImageId, string Path, string To, TidyProblem Problem);

public sealed class Unmoved
{
	private readonly Lock _lock = new();
	private readonly Dictionary<int, UnmovedFile> _files = [];

	public int Count
	{
		get
		{
			lock (_lock)
			{
				return _files.Count;
			}
		}
	}

	public IReadOnlyList<UnmovedFile> List()
	{
		lock (_lock)
		{
			return [.. _files.Values.OrderBy(file => file.Path, StringComparer.Ordinal)];
		}
	}

	public void Add(UnmovedFile file)
	{
		lock (_lock)
		{
			_files[file.FileId] = file;
		}
	}

	public void Forget(int fileId)
	{
		lock (_lock)
		{
			_files.Remove(fileId);
		}
	}

	public void ForgetImages(IEnumerable<int> imageIds)
	{
		var images = imageIds.ToHashSet();
		lock (_lock)
		{
			foreach (var file in _files.Values.Where(file => images.Contains(file.ImageId)).ToList())
			{
				_files.Remove(file.FileId);
			}
		}
	}

	public void Clear()
	{
		lock (_lock)
		{
			_files.Clear();
		}
	}
}
