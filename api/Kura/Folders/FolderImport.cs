using Kura.Data;
using Kura.Libraries;
using Kura.Tags;
using Microsoft.EntityFrameworkCore;

namespace Kura.Folders;

public sealed class FolderImport(Library library, TimeProvider time, ILogger<FolderImport> logger) : IAsyncDisposable
{
	private const int Batch = 500;

	private readonly CancellationTokenSource _stop = new();
	private readonly SemaphoreSlim _wake = new(0);
	private readonly Lock _requests = new();
	private ImportPlan? _next;
	private Task? _loop;

	public void Start(ImportPlan plan)
	{
		lock (_requests)
		{
			_next = plan;
			_loop ??= Task.Run(() => LoopAsync(_stop.Token));
			if (_wake.CurrentCount == 0)
			{
				_wake.Release();
			}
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

	public static async Task ApplyAsync(LibraryDb db, TimeProvider time, ImportPlan plan, IReadOnlyCollection<int> images, CancellationToken cancellation)
	{
		var files = (await db.Files.AsNoTracking()
				.Where(f => f.ImageId != null && images.Contains(f.ImageId.Value) && !f.Missing)
				.Select(f => new { ImageId = f.ImageId!.Value, f.Path })
				.ToListAsync(cancellation))
			.ToLookup(f => f.ImageId, f => f.Path);
		bool ratings = await db.RatingsOnAsync(cancellation);
		var tracked = await db.Images.Where(i => images.Contains(i.ImageId)).ToListAsync(cancellation);
		var rows = (await db.ImageTags.Where(t => images.Contains(t.ImageId)).ToListAsync(cancellation)).ToLookup(t => t.ImageId);
		var tagged = new List<int>();
		foreach (var image in tracked.Where(image => files.Contains(image.ImageId)))
		{
			var gives = plan.ForFiles(files[image.ImageId]);
			if (Give(db, image.ImageId, gives.Tags, rows[image.ImageId]))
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
			var tags = new LibraryTags(db, time);
			await tags.RecomputeImpliedAsync(await tags.GraphAsync(cancellation), tagged, cancellation);
		}
	}

	public static bool Give(LibraryDb db, int imageId, IReadOnlySet<int> tags, IEnumerable<ImageTag> rows)
	{
		bool changed = false;
		var had = rows.ToDictionary(row => row.TagId);
		foreach (int tag in tags)
		{
			if (!had.TryGetValue(tag, out var row))
			{
				db.ImageTags.Add(new ImageTag { ImageId = imageId, TagId = tag, Source = TagSource.Folder });
				changed = true;
			}
			else if (row.Source is null)
			{
				row.Source = TagSource.Folder;
				changed = true;
			}
		}

		return changed;
	}

	private async Task LoopAsync(CancellationToken cancellation)
	{
		while (!cancellation.IsCancellationRequested)
		{
			try
			{
				await _wake.WaitAsync(cancellation);
				ImportPlan? plan;
				lock (_requests)
				{
					plan = _next;
					_next = null;
				}

				if (plan is not null)
				{
					await RunAsync(plan, cancellation);
				}
			}
			catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
			{
				return;
			}
			catch (Exception e)
			{
				logger.LogError(e, "Importing the folders of the library at {Root} failed", library.Root);
				library.SetImporting(null);
			}
		}
	}

	private async Task RunAsync(ImportPlan plan, CancellationToken cancellation)
	{
		int total;
		await using (var db = library.OpenDb())
		{
			total = await Shown(db).CountAsync(cancellation);
		}

		int done = 0;
		int after = 0;
		library.SetImporting(new ImportProgress(0, total));
		try
		{
			while (true)
			{
				await using var db = library.OpenDb();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
				var batch = await Shown(db).Where(i => i.ImageId > after).OrderBy(i => i.ImageId).Select(i => i.ImageId).Take(Batch).ToListAsync(cancellation);
				if (batch.Count == 0)
				{
					break;
				}

				await ApplyAsync(db, time, plan, batch, cancellation);
				await transaction.CommitAsync(cancellation);
				after = batch[^1];
				done += batch.Count;
				library.SetImporting(new ImportProgress(done, Math.Max(total, done)));
			}
		}
		finally
		{
			library.SetImporting(null, imported: true);
		}
	}

	private static IQueryable<Image> Shown(LibraryDb db) => db.Images.Where(i => i.Files.Any(f => !f.Missing));
}
