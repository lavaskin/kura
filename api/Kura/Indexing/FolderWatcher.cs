namespace Kura.Indexing;

public sealed class FolderWatcher : IDisposable
{
	private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(500);
	private static readonly TimeSpan Longest = TimeSpan.FromSeconds(3);

	private readonly string _root;
	private readonly Indexer _indexer;
	private readonly TimeProvider _time;
	private readonly FileSystemWatcher _watcher;
	private readonly ITimer _flush;
	private readonly Lock _pendingLock = new();
	private HashSet<string> _pending = new(StringComparer.Ordinal);
	private long _firstPendingAt;

	public FolderWatcher(string root, Indexer indexer, TimeProvider time, ILogger logger)
	{
		_root = root;
		_indexer = indexer;
		_time = time;
		_flush = time.CreateTimer(_ => Flush(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
		_watcher = new FileSystemWatcher(root)
		{
			IncludeSubdirectories = true,
			NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite | NotifyFilters.Attributes,
		};
		_watcher.Created += (_, e) => Changed(e.FullPath);
		_watcher.Changed += (_, e) => Changed(e.FullPath);
		_watcher.Deleted += (_, e) => Changed(e.FullPath);
		_watcher.Renamed += (_, e) =>
		{
			Changed(e.OldFullPath);
			Changed(e.FullPath);
		};
		_watcher.Error += (_, e) =>
		{
			logger.LogWarning(e.GetException(), "Lost track of changes in {Root}, so kura is checking the whole folder.", root);
			indexer.RequestFullPass();
		};
	}

	public void Start() => _watcher.EnableRaisingEvents = true;

	public void Dispose()
	{
		_watcher.Dispose();
		_flush.Dispose();
		lock (_pendingLock)
		{
			if (_pending.Count > 0)
			{
				_pending.Clear();
				_indexer.RequestExpectedPaths([]);
			}
		}
	}

	private void Changed(string fullPath)
	{
		string relative = Path.GetRelativePath(_root, fullPath);
		if (relative == "." || relative.StartsWith("..", StringComparison.Ordinal) || IndexableFiles.IsHiddenPath(relative))
		{
			return;
		}

		lock (_pendingLock)
		{
			if (_pending.Count == 0)
			{
				_firstPendingAt = _time.GetTimestamp();
				_indexer.ExpectPaths();
			}

			_pending.Add(relative);
			var left = Longest - _time.GetElapsedTime(_firstPendingAt);
			_flush.Change(left < Quiet ? (left > TimeSpan.Zero ? left : TimeSpan.Zero) : Quiet, Timeout.InfiniteTimeSpan);
		}
	}

	private void Flush()
	{
		lock (_pendingLock)
		{
			if (_pending.Count > 0)
			{
				_indexer.RequestExpectedPaths(_pending);
				_pending = new HashSet<string>(StringComparer.Ordinal);
			}
		}
	}
}
