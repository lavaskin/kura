using Kura.Data;
using Kura.Indexing;
using Kura.Libraries;
using Kura.Tags;
using Microsoft.EntityFrameworkCore;

namespace Kura.Folders;

public sealed class Importer(Library library, Indexer indexer, TimeProvider time, ILogger<Importer> logger) : IAsyncDisposable
{
	private const int Batch = 500;
	private static readonly TimeSpan CatchUpEvery = TimeSpan.FromSeconds(2);

	private readonly CancellationTokenSource _stop = new();
	private readonly SemaphoreSlim _wake = new(0);
	private readonly Lock _requests = new();
	private readonly Queue<ImportPlan> _plans = new();
	private bool _running;
	private Task? _loop;

	public bool Busy
	{
		get
		{
			lock (_requests)
			{
				return _running || _plans.Count > 0;
			}
		}
	}

	public void Start(ImportPlan plan)
	{
		lock (_requests)
		{
			if (_stop.IsCancellationRequested)
			{
				return;
			}

			bool idle = !_running && _plans.Count == 0;
			_plans.Enqueue(plan);
			if (idle)
			{
				library.StartImporting(InitialProgress());
			}

			_loop ??= Task.Run(() => LoopAsync(_stop.Token));
			_wake.Release();
		}
	}

	public async ValueTask DisposeAsync()
	{
		await _stop.CancelAsync();
		if (_loop is not null)
		{
			await _loop;
		}

		_stop.Dispose();
	}

	private bool AnotherWaiting
	{
		get
		{
			lock (_requests)
			{
				return _plans.Count > 0;
			}
		}
	}

	private async Task LoopAsync(CancellationToken cancellation)
	{
		try
		{
			while (!cancellation.IsCancellationRequested)
			{
				try
				{
					await _wake.WaitAsync(cancellation);
					ImportPlan plan;
					lock (_requests)
					{
						if (_plans.Count == 0)
						{
							continue;
						}

						plan = _plans.Dequeue();
						_running = true;
					}

					await RunAsync(plan, cancellation);
				}
				catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
				{
					return;
				}
				catch (Exception e) when (!cancellation.IsCancellationRequested)
				{
					logger.LogError(e, "Importing the folders of the library at {Root} failed", library.Root);
				}
				catch (Exception e)
				{
					logger.LogWarning(e, "Importing the folders of the library at {Root} failed while it was stopping", library.Root);
					return;
				}
				finally
				{
					lock (_requests)
					{
						if (_running)
						{
							_running = false;
							library.EndImporting(null, null);
						}
					}
				}
			}
		}
		finally
		{
			lock (_requests)
			{
				if (_running || _plans.Count > 0)
				{
					_running = false;
					_plans.Clear();
					library.EndImporting(null, null);
				}
			}
		}
	}

	private async Task RunAsync(ImportPlan plan, CancellationToken cancellation)
	{
		DateTime? finishedAt = null;
		string? error = null;
		library.ClearImportError();
		try
		{
			int done = 0;
			int after = 0;
			while (true)
			{
				if (library.WhyNotThere() is { } gone)
				{
					library.MarkUnavailable(gone);
					return;
				}

				var idle = indexer.Idle;
				bool caughtUp = idle.IsCompleted;
				var (batch, left) = await ApplyBatchAsync(plan, after, cancellation);
				if (batch.Count > 0)
				{
					after = batch[^1];
					done += batch.Count;
				}

				library.SetImporting(new ImportProgress(done, done + left + StillToIndex()));
				if (batch.Count > 0)
				{
					continue;
				}

				if (caughtUp || AnotherWaiting)
				{
					break;
				}

				await Task.WhenAny(idle, Task.Delay(CatchUpEvery, time, cancellation));
				cancellation.ThrowIfCancellationRequested();
			}

			finishedAt = await FinishAsync(cancellation);
		}
		catch (Exception e) when (!cancellation.IsCancellationRequested)
		{
			logger.LogError(e, "Importing the folders of the library at {Root} failed", library.Root);
			error = library.CheckStillThere() ? BackgroundFailures.Importing(e) : null;
		}
		finally
		{
			EndRun(finishedAt, error);
		}
	}

	private void EndRun(DateTime? finishedAt, string? error)
	{
		lock (_requests)
		{
			_running = false;
			if (_plans.Count == 0 || _stop.IsCancellationRequested)
			{
				_plans.Clear();
				library.EndImporting(finishedAt, error);
			}
			else
			{
				library.FinishImportPass(finishedAt, error, InitialProgress());
			}
		}
	}

	private ImportProgress InitialProgress() => new(0, library.Status.Counts.Images + StillToIndex());

	private async Task<DateTime> FinishAsync(CancellationToken cancellation)
	{
		var at = time.GetUtcNow().UtcDateTime;
		await using var db = library.OpenDb();
		await db.Settings.ExecuteUpdateAsync(set => set.SetProperty(s => s.LastImportAt, at), cancellation);
		return at;
	}

	private int StillToIndex() => library.Status.Indexing.Progress is { } indexing ? Math.Max(indexing.Found - indexing.Done, 0) : 0;

	private async Task<(List<int> Batch, int Left)> ApplyBatchAsync(ImportPlan plan, int after, CancellationToken cancellation)
	{
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		var batch = await Shown(db).Where(i => i.ImageId > after).OrderBy(i => i.ImageId).Select(i => i.ImageId).Take(Batch).ToListAsync(cancellation);
		if (batch.Count > 0)
		{
			await ApplyAsync(db, await StillThereAsync(db, plan, cancellation), batch, cancellation);
			await transaction.CommitAsync(cancellation);
		}

		int last = batch.Count > 0 ? batch[^1] : after;
		return (batch, await Shown(db).CountAsync(i => i.ImageId > last, cancellation));
	}

	private static async Task<ImportPlan> StillThereAsync(LibraryDb db, ImportPlan plan, CancellationToken cancellation)
	{
		var planned = plan.Tags.ToList();
		var there = await db.Tags.Where(t => planned.Contains(t.TagId)).Select(t => t.TagId).ToHashSetAsync(cancellation);
		return there.Count == planned.Count ? plan : plan.Keeping(there);
	}

	private async Task ApplyAsync(LibraryDb db, ImportPlan plan, IReadOnlyCollection<int> images, CancellationToken cancellation)
	{
		var files = (await db.Files.AsNoTracking()
				.Where(f => f.ImageId != null && images.Contains(f.ImageId.Value) && !f.Missing)
				.Select(f => new { ImageId = f.ImageId!.Value, f.Path })
				.ToListAsync(cancellation))
			.ToLookup(f => f.ImageId, f => f.Path);
		bool ratings = await db.RatingsOnAsync(cancellation);
		var tracked = await db.Images.Where(i => images.Contains(i.ImageId)).ToListAsync(cancellation);
		var given = new Dictionary<int, IReadOnlySet<int>>();
		foreach (var image in tracked.Where(image => files.Contains(image.ImageId)))
		{
			var gives = plan.ForFiles(files[image.ImageId]);
			given[image.ImageId] = gives.Tags;
			if (ratings && image.Rating == Rating.Unrated)
			{
				image.Rating = Ratings.Lowest(gives.Ratings);
			}

			image.Archived |= gives.Sorted;
		}

		await new LibraryTags(db, time).GiveFromFoldersAsync(given, cancellation);
	}

	private static IQueryable<Image> Shown(LibraryDb db) => db.Images.Where(i => i.Files.Any(f => !f.Missing));
}
