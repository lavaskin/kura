using Kura.Data;
using Kura.Libraries;
using Kura.Tags;
using Microsoft.EntityFrameworkCore;

namespace Kura.Suggestions;

public sealed class Suggester(Library library, Danbooru danbooru, TimeProvider time, ILogger<Suggester> logger) : IAsyncDisposable
{
	private const int HashesPerImage = 2;

	private readonly CancellationTokenSource _stop = new();
	private readonly Lock _requests = new();
	private bool _wanted;
	private bool _asked;
	private bool _stopped;
	private bool _running;
	private CancellationTokenSource? _stopRun;
	private Task _run = Task.CompletedTask;

	public void Start(bool asked)
	{
		lock (_requests)
		{
			if (_stopped)
			{
				return;
			}

			_wanted = true;
			_asked |= asked;
			if (!_running)
			{
				_running = true;
				_run = Task.Run(() => LoopAsync(_stop.Token));
			}
		}
	}

	public void Stop()
	{
		lock (_requests)
		{
			_wanted = false;
			_asked = false;
			_ = _stopRun?.CancelAsync();
		}
	}

	public async ValueTask DisposeAsync()
	{
		Task run;
		lock (_requests)
		{
			_stopped = true;
			run = _run;
		}

		await _stop.CancelAsync();
		await run;
		_stop.Dispose();
	}

	private async Task LoopAsync(CancellationToken cancellation)
	{
		while (true)
		{
			bool asked;
			using var stopRun = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
			lock (_requests)
			{
				if (!_wanted || cancellation.IsCancellationRequested)
				{
					_running = false;
					return;
				}

				asked = _asked;
				_wanted = false;
				_asked = false;
				_stopRun = stopRun;
			}

			await RunAsync(asked, stopRun.Token);
			lock (_requests)
			{
				_stopRun = null;
			}
		}
	}

	private async Task RunAsync(bool asked, CancellationToken cancellation)
	{
		if (!library.Status.LookUp.Suggestions)
		{
			return;
		}

		LookUpResult? result = null;
		string? error = null;
		library.ClearLookUpError();
		try
		{
			var waiting = await WaitingAsync(cancellation);
			if (waiting.Count == 0 && !asked)
			{
				return;
			}

			int found = 0;
			int done = 0;
			foreach (var batch in Batches(waiting))
			{
				library.SetLookingUp(new LookUpProgress(done, waiting.Count));
				var posts = await danbooru.FindAsync([.. batch.SelectMany(image => image.Hashes).Distinct()], cancellation);
				found += await SaveAsync(batch, posts, cancellation);
				done += batch.Count;
			}

			result = new LookUpResult(waiting.Count, found);
		}
		catch (Exception e) when (!cancellation.IsCancellationRequested)
		{
			logger.LogError(e, "Looking up suggestions for the library at {Root} failed", library.Root);
			error = library.CheckStillThere() ? BackgroundFailures.LookingUp(e) : null;
		}
		catch (Exception e)
		{
			logger.LogDebug(e, "Looking up suggestions for the library at {Root} stopped", library.Root);
		}
		finally
		{
			library.EndLookingUp(result, error);
		}
	}

	private async Task<List<Waiting>> WaitingAsync(CancellationToken cancellation)
	{
		await using var db = library.OpenDb();
		var from = await db.Settings.Select(s => s.LookUpFrom).SingleAsync(cancellation);
		var images = await db.Images
			.Where(i => i.Lookup == null && i.Files.Any(f => !f.Missing) && (from == LookUpFrom.All || !i.Archived))
			.OrderByDescending(i => i.ImageId)
			.Select(i => new { i.ImageId, i.Md5 })
			.ToListAsync(cancellation);
		if (images.Count == 0)
		{
			return [];
		}

		var files = (await db.Files
				.Where(f => !f.Missing && f.ImageId != null && f.Image!.Lookup == null && (from == LookUpFrom.All || !f.Image.Archived))
				.OrderBy(f => f.FileId)
				.Select(f => new { ImageId = f.ImageId!.Value, f.Path })
				.ToListAsync(cancellation))
			.ToLookup(f => f.ImageId, f => LibraryDb.FileName(f.Path));
		return [.. images.Select(i => new Waiting(i.ImageId, HashesOf(i.Md5, files[i.ImageId]), [.. files[i.ImageId]]))];
	}

	private static IEnumerable<List<Waiting>> Batches(List<Waiting> waiting)
	{
		var batch = new List<Waiting>();
		var hashes = new HashSet<string>(StringComparer.Ordinal);
		foreach (var image in waiting)
		{
			int added = image.Hashes.Count(hash => !hashes.Contains(hash));
			if (batch.Count > 0 && hashes.Count + added > Danbooru.HashesAtOnce)
			{
				yield return batch;
				batch = [];
				hashes.Clear();
			}

			batch.Add(image);
			hashes.UnionWith(image.Hashes);
		}

		if (batch.Count > 0)
		{
			yield return batch;
		}
	}

	private static List<string> HashesOf(string md5, IEnumerable<string> fileNames) =>
		[.. fileNames.Select(DanbooruFileName.Md5In).OfType<string>().Prepend(md5).Distinct().Take(HashesPerImage)];

	private async Task<int> SaveAsync(IReadOnlyCollection<Waiting> batch, IReadOnlyDictionary<string, DanbooruPost> posts, CancellationToken cancellation)
	{
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		var tags = new LibraryTags(db, time);
		var ids = batch.Select(image => image.ImageId).ToList();
		var still = await db.Images.Where(i => ids.Contains(i.ImageId) && i.Lookup == null).ToDictionaryAsync(i => i.ImageId, cancellation);
		var saving = batch.Where(image => still.ContainsKey(image.ImageId)).ToList();
		var now = time.GetUtcNow().UtcDateTime;
		DanbooruFileName? reader = null;
		var suggested = new Dictionary<int, List<DanbooruTag>>();
		int found = 0;
		foreach (var image in saving)
		{
			var post = image.Hashes.Select(posts.GetValueOrDefault).FirstOrDefault(p => p is not null);
			var lookup = new DanbooruLookup { ImageId = image.ImageId, DateLookedUp = now, PostId = post?.Id, Rating = post?.Rating ?? Rating.Unrated };
			db.DanbooruLookups.Add(lookup);
			still[image.ImageId].Source ??= ImageSource.LinkIn(post?.Source);
			if (post is null && image.FileNames.Any(DanbooruFileName.Matches))
			{
				reader ??= await ReaderAsync(db, tags, cancellation);
			}

			var names = post?.Tags ?? (reader is null ? [] : [.. image.FileNames.SelectMany(reader.Read)]);
			suggested[image.ImageId] = await SearchableAsync(tags, names, cancellation);
			if (post is not null || suggested[image.ImageId].Count > 0)
			{
				found++;
			}
		}

		var rows = await SuggestedTagsAsync(db, suggested.Values.SelectMany(names => names), cancellation);
		db.Suggestions.AddRange(suggested.SelectMany(image => image.Value.Select(tag => new Suggestion { ImageId = image.Key, SuggestedTag = rows[tag.Name] })));
		await db.SaveChangesAsync(cancellation);
		await transaction.CommitAsync(cancellation);
		return found;
	}

	private static async Task<List<DanbooruTag>> SearchableAsync(LibraryTags tags, IEnumerable<DanbooruTag> suggested, CancellationToken cancellation)
	{
		var names = await tags.NamesAsync(cancellation);
		return
		[
			.. suggested
				.Select(tag => tag with { Name = TagNames.Normalise(tag.Name) })
				.Where(tag => names.WhyNot(tag.Name) is null)
				.DistinctBy(tag => tag.Name),
		];
	}

	private static async Task<Dictionary<string, SuggestedTag>> SuggestedTagsAsync(LibraryDb db, IEnumerable<DanbooruTag> suggested, CancellationToken cancellation)
	{
		var wanted = suggested.DistinctBy(tag => tag.Name).ToList();
		var names = wanted.Select(tag => tag.Name).ToList();
		var rows = await db.SuggestedTags.Where(s => names.Contains(s.Name)).ToDictionaryAsync(s => s.Name, cancellation);
		foreach (var tag in wanted.Where(tag => !rows.ContainsKey(tag.Name)))
		{
			rows[tag.Name] = db.SuggestedTags.Add(new SuggestedTag { Name = tag.Name, Category = tag.Category }).Entity;
		}

		return rows;
	}

	private static async Task<DanbooruFileName> ReaderAsync(LibraryDb db, LibraryTags tags, CancellationToken cancellation)
	{
		var names = await tags.NamesAsync(cancellation);
		var categories = new Dictionary<int, SuggestedCategory>();
		foreach (var category in (SuggestedCategory[])[SuggestedCategory.Series, SuggestedCategory.Character, SuggestedCategory.Artist])
		{
			if (ImageSuggestions.CategoryIn(names, category) is { } id)
			{
				categories.TryAdd(id, category);
			}
		}

		var ids = categories.Keys.ToList();
		var known = await db.Tags
			.Where(t => ids.Contains(t.CategoryId))
			.Select(t => new { t.Name, t.CategoryId, Aliases = t.Aliases.Select(a => a.Name).ToList() })
			.ToListAsync(cancellation);
		return new DanbooruFileName(known.SelectMany(t => t.Aliases.Prepend(t.Name).Select(called => new KnownTag(t.Name, categories[t.CategoryId], called))));
	}

	private sealed record Waiting(int ImageId, IReadOnlyList<string> Hashes, IReadOnlyList<string> FileNames);
}
