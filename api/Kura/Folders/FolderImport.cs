using Kura.Data;
using Kura.Libraries;
using Kura.Tags;
using Microsoft.EntityFrameworkCore;

namespace Kura.Folders;

public sealed class FolderImport(Library library, TimeProvider time, ILogger<FolderImport> logger) : IAsyncDisposable
{
	private const int Batch = 500;
	private static readonly TimeSpan CatchUpEvery = TimeSpan.FromSeconds(2);

	private readonly CancellationTokenSource _stop = new();
	private readonly SemaphoreSlim _wake = new(0);
	private readonly Lock _requests = new();
	private readonly Queue<ImportPlan> _plans = new();
	private Task? _loop;

	public void Start(ImportPlan plan)
	{
		lock (_requests)
		{
			_plans.Enqueue(plan);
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
		while (!cancellation.IsCancellationRequested)
		{
			try
			{
				await _wake.WaitAsync(cancellation);
				ImportPlan plan;
				lock (_requests)
				{
					plan = _plans.Dequeue();
				}

				await RunAsync(plan, cancellation);
			}
			catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
			{
				return;
			}
			catch (Exception e)
			{
				logger.LogError(e, "Importing the folders of the library at {Root} failed", library.Root);
			}
		}
	}

	private async Task RunAsync(ImportPlan plan, CancellationToken cancellation)
	{
		bool finished = false;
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

				var indexed = library.UntilIndexed;
				bool caughtUp = indexed.IsCompleted;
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

				await Task.WhenAny(indexed, Task.Delay(CatchUpEvery, time, cancellation));
				cancellation.ThrowIfCancellationRequested();
			}

			finished = true;
		}
		finally
		{
			library.SetImporting(null, imported: finished);
		}
	}

	private int StillToIndex() => library.Status.Indexing is { } indexing ? Math.Max(indexing.Found - indexing.Done, 0) : 0;

	private async Task<(List<int> Batch, int Left)> ApplyBatchAsync(ImportPlan plan, int after, CancellationToken cancellation)
	{
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		var batch = await Shown(db).Where(i => i.ImageId > after).OrderBy(i => i.ImageId).Select(i => i.ImageId).Take(Batch).ToListAsync(cancellation);
		if (batch.Count > 0)
		{
			await ApplyAsync(db, plan, batch, cancellation);
			await transaction.CommitAsync(cancellation);
		}

		int last = batch.Count > 0 ? batch[^1] : after;
		return (batch, await Shown(db).CountAsync(i => i.ImageId > last, cancellation));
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
		var rows = (await db.ImageTags.Where(t => images.Contains(t.ImageId)).ToListAsync(cancellation)).ToLookup(t => t.ImageId);
		var tags = new LibraryTags(db, time);
		var tagged = new List<int>();
		foreach (var image in tracked.Where(image => files.Contains(image.ImageId)))
		{
			var gives = plan.ForFiles(files[image.ImageId]);
			if (tags.GiveFromFolders(image.ImageId, gives.Tags, rows[image.ImageId]))
			{
				tagged.Add(image.ImageId);
			}

			if (ratings && image.Rating == Rating.Unrated)
			{
				image.Rating = Ratings.Lowest(gives.Ratings);
			}

			image.Archived |= gives.Sorted;
		}

		await db.SaveChangesAsync(cancellation);
		if (tagged.Count > 0)
		{
			await tags.RecomputeImpliedAsync(await tags.GraphAsync(cancellation), tagged, cancellation);
		}
	}

	private static IQueryable<Image> Shown(LibraryDb db) => db.Images.Where(i => i.Files.Any(f => !f.Missing));
}
