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

	public bool Has(int fileId)
	{
		lock (_lock)
		{
			return _files.ContainsKey(fileId);
		}
	}

	public void ForgetGone(IReadOnlyCollection<UnmovedFile> files, IReadOnlyDictionary<int, string> paths)
	{
		lock (_lock)
		{
			foreach (var file in files.Where(file => paths.GetValueOrDefault(file.FileId) != file.Path))
			{
				if (_files.TryGetValue(file.FileId, out var listed) && listed == file)
				{
					_files.Remove(file.FileId);
				}
			}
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
