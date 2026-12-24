using System.Text.RegularExpressions;
using Kura.Data;
using Kura.Desktop;
using Kura.Http;
using Kura.Indexing;
using Kura.Models;
using Kura.Suggestions;
using Kura.Tags;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;

namespace Kura.Libraries;

public sealed record Original(string Path, string ContentType);

public sealed partial class ImageService(LibraryService libraries, FileManager fileManager, TimeProvider time)
{
	private const int PageSize = 100;
	private const int LargestPage = 500;

	private static readonly FileExtensionContentTypeProvider ContentTypes = new();

	public async Task<ImagePageResponse> PageAsync(string libraryId, ImageListRequest list, ImagePageRequest paging, CancellationToken cancellation)
	{
		var query = new ImageQuery(list);
		int take = Math.Clamp(paging.Limit ?? PageSize, 1, LargestPage);
		if (!paging.Fold)
		{
			return await UnfoldedPageAsync(libraryId, query, paging, take, cancellation);
		}

		var from = paging.Cursor is null ? null : query.Read(paging.Cursor) ?? throw RefusedException.Unreadable("cursor");
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		var shown = await ShownAsync(db, query, paging, cancellation);
		var tiles = ImageQuery.Folded(shown);
		if (from is not null)
		{
			tiles = query.Past(tiles, from);
		}

		var images = await query.InOrder(tiles).Take(take + 1).Select(ImageQuery.Placed).ToListAsync(cancellation);
		var page = images.Take(take).ToList();
		var setIds = SetMembers.SetIdsOf(page);
		var folded = await shown.IdsBySetAsync(setIds, cancellation);
		var matching = list.Safe
			? await (await ShownAsync(db, new ImageQuery(list with { Safe = false }), paging, cancellation)).IdsBySetAsync(setIds, cancellation)
			: folded;
		return new ImagePageResponse(
			[.. page.Select(i => i.SetId is { } setId ? i.Image with { Set = FoldedSet(setId, folded, matching) } : i.Image)],
			images.Count > take ? query.PositionOf(page[^1].Image).Token : null);
	}

	private static FoldedSetResponse FoldedSet(int setId, ILookup<int, int> folded, ILookup<int, int> matching) =>
		new(setId, [.. folded[setId]], [.. matching[setId].Except(folded[setId])]);

	private async Task<ImagePageResponse> UnfoldedPageAsync(
		string libraryId,
		ImageQuery query,
		ImagePageRequest paging,
		int take,
		CancellationToken cancellation)
	{
		var from = paging.Cursor is null ? null : query.ReadUnfolded(paging.Cursor) ?? throw RefusedException.Unreadable("cursor");
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		var shown = await ShownAsync(db, query, paging, cancellation);
		var items = await new UnfoldedOrder(db, query, shown).ListAsync(from, take + 1, cancellation);
		return new ImagePageResponse(
			[.. items.Take(take).Select(i => i.Image)],
			items.Count > take ? items[take - 1].Position.Token : null);
	}

	private async Task<IQueryable<Image>> ShownAsync(LibraryDb db, ImageQuery query, ImagePageRequest paging, CancellationToken cancellation)
	{
		var shown = await query.ShownAsync(db, new LibraryTags(db, time), cancellation);
		return paging.After is { } after ? shown.Where(i => i.ImageId > after) : shown;
	}

	public async Task<ImageDetailsResponse> DetailsAsync(
		string libraryId,
		int imageId,
		ImageListRequest list,
		ImageDetailsRequest details,
		CancellationToken cancellation)
	{
		var query = new ImageQuery(list);
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();

		var placed = await db.Images
			.Where(i => i.ImageId == imageId && i.Files.Any(f => !f.Missing))
			.Select(ImageQuery.Placed)
			.SingleOrDefaultAsync(cancellation) ?? throw RefusedException.NotFound("Couldn't find that image.");
		var set = placed.SetId is { } setId ? await SetService.ReadAsync(db, setId, cancellation) : null;
		string? source = await db.Images.Where(i => i.ImageId == imageId).Select(i => i.Source).SingleOrDefaultAsync(cancellation);
		var files = await db.Files
			.Where(f => f.ImageId == imageId)
			.OrderBy(f => f.Missing)
			.ThenBy(f => f.FileId)
			.Select(f => new ImageFileResponse(f.FileId, f.Path, f.Missing))
			.ToListAsync(cancellation);
		var libraryTags = new LibraryTags(db, time);
		var tags = await libraryTags.OfImageAsync(imageId, cancellation);

		var suggestions = await ImageSuggestions.OfImageAsync(db, libraryTags, imageId, cancellation);

		var shown = await query.ShownAsync(db, libraryTags, cancellation);
		var around = details.Fold
			? await FoldedNeighboursAsync(query, shown, placed, details.Remaining, cancellation)
			: await new UnfoldedOrder(db, query, shown).AroundAsync(placed, details.Remaining, cancellation);
		int similar = await db.SimilarPairs
			.Where(SimilarImages.Shown(library.Status.SimilarAlike))
			.CountAsync(p => p.ImageId == imageId || p.OtherImageId == imageId, cancellation);
		return new ImageDetailsResponse(placed.Image, files, tags, suggestions, around.Previous, around.Next, around.Remaining, set, similar, source);
	}

	private static async Task<ImageNeighbours> FoldedNeighboursAsync(
		ImageQuery query,
		IQueryable<Image> shown,
		PlacedImage image,
		bool countRemaining,
		CancellationToken cancellation)
	{
		var tiles = ImageQuery.Folded(shown);
		var tile = image.SetId is { } setId
			? await tiles.Where(i => i.ImageSetId == setId).Select(ImageQuery.Response).SingleOrDefaultAsync(cancellation)
			: null;
		var at = query.PositionOf(tile ?? image.Image);
		var after = query.Past(tiles, at);
		var next = await query.InOrder(after)
			.Select(ImageQuery.Response)
			.FirstOrDefaultAsync(cancellation);
		var previous = await query.InOrder(query.Past(tiles, at, backwards: true), backwards: true)
			.Select(ImageQuery.Response)
			.FirstOrDefaultAsync(cancellation);
		int? remaining = countRemaining
			? await after.CountAsync(cancellation)
				+ (tile is not null || (image.SetId is null && await tiles.AnyAsync(i => i.ImageId == image.Image.Id, cancellation)) ? 1 : 0)
			: null;
		return new ImageNeighbours(previous, next, remaining);
	}

	public async Task<Original> OriginalAsync(string libraryId, string sha256, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		string? path = Sha256().IsMatch(sha256)
			? await db.Files
				.Where(f => !f.Missing && f.Image!.Sha256 == sha256)
				.OrderBy(f => f.FileId)
				.Select(f => f.Path)
				.FirstOrDefaultAsync(cancellation)
			: null;
		string full = library.FileOnDisk(path) ?? throw RefusedException.NotFound("Couldn't find that image's file.");
		return new Original(full, ContentTypes.TryGetContentType(full, out string? known) ? known : "application/octet-stream");
	}

	public string ThumbnailPath(string libraryId, string sha256)
	{
		var library = libraries.Find(libraryId);
		string? path = Sha256().IsMatch(sha256) ? library.Thumbnails.PathOf(sha256) : null;
		return path is not null && File.Exists(path) ? path : throw RefusedException.NotFound("Couldn't find that thumbnail.");
	}

	public async Task<ImageCountResponse> CountAsync(string libraryId, ImageListRequest list, int? through, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		var shown = await ChosenImages.QueryAsync(db, new LibraryTags(db, time), new ImageChoiceRequest(null, list, through), "Couldn't count the images", cancellation);
		return new ImageCountResponse(await shown.CountAsync(cancellation));
	}

	public async Task<SelectionResponse> SelectionAsync(string libraryId, ImageChoiceRequest request, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		var tags = new LibraryTags(db, time);
		var chosen = await ChosenImages.QueryAsync(db, tags, request, "Couldn't look at the images", cancellation);
		var kinds = await chosen
			.GroupBy(i => new { i.Archived, i.Rating })
			.Select(g => new { g.Key.Archived, g.Key.Rating, Count = g.Count() })
			.ToListAsync(cancellation);
		var ids = chosen.Select(i => i.ImageId);
		int files = await db.Files.CountAsync(f => !f.Missing && f.ImageId != null && ids.Contains(f.ImageId.Value), cancellation);
		var counts = await db.ImageTags
			.Where(t => ids.Contains(t.ImageId))
			.GroupBy(t => t.TagId)
			.Select(g => new { TagId = g.Key, Count = g.Count(), Given = g.Count(t => t.Source != null), FromFolders = g.Count(t => t.Source == TagSource.Folder) })
			.ToListAsync(cancellation);
		var tagIds = counts.Select(c => c.TagId).ToList();
		var found = await db.Tags
			.Where(t => tagIds.Contains(t.TagId))
			.Select(t => new { t.TagId, t.Name, t.CategoryId })
			.ToDictionaryAsync(t => t.TagId, cancellation);
		var positions = await db.Categories.ToDictionaryAsync(c => c.CategoryId, c => c.Position, cancellation);
		var graph = counts.Any(c => c.Given < c.Count) ? await tags.GraphAsync(cancellation) : new TagGraph([]);
		var implying = graph.Implying(counts.Where(c => c.Given > 0).Select(c => c.TagId));
		int inSet = await chosen.CountAsync(i => i.ImageSetId != null, cancellation);
		int sets = inSet == 0 ? 0 : await chosen.Where(i => i.ImageSetId != null).Select(i => i.ImageSetId!.Value).Distinct().CountAsync(cancellation);
		return new SelectionResponse(
			kinds.Sum(k => k.Count),
			kinds.Where(k => !k.Archived).Sum(k => k.Count),
			kinds.Where(k => k.Archived).Sum(k => k.Count),
			files,
			[.. kinds.GroupBy(k => k.Rating).OrderBy(g => g.Key).Select(g => new RatingCountResponse(g.Key, g.Sum(k => k.Count)))],
			[
				.. counts
					.Select(c => (Counted: c, Tag: found[c.TagId]))
					.OrderBy(t => positions[t.Tag.CategoryId])
					.ThenBy(t => t.Tag.Name, StringComparer.Ordinal)
					.Select(t => new SelectedTagResponse(
						t.Tag.TagId,
						t.Tag.Name,
						t.Tag.CategoryId,
						t.Counted.Count,
						t.Counted.Given,
						t.Counted.FromFolders,
						t.Counted.Given < t.Counted.Count
							? [.. implying[t.Tag.TagId].Select(id => found[id].Name).Order(StringComparer.Ordinal)]
							: [])),
			],
			inSet,
			sets);
	}

	public async Task<ChangedImagesResponse> ChangeAsync(string libraryId, ChangeImagesRequest request, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		var chosen = await ChosenImages.QueryAsync(db, new LibraryTags(db, time), request, "Couldn't change the images", cancellation);
		if (request.Rating is not null && !await db.RatingsOnAsync(cancellation))
		{
			throw RefusedException.Conflict("Couldn't rate the images: ratings are off in this library. Turn them on in its settings.");
		}

		var (archived, rating) = (request.Archived, request.Rating);
		var changing = (await chosen.Select(i => new { i.ImageId, i.Archived, i.Rating }).ToListAsync(cancellation))
			.Where(i => (archived is { } a && i.Archived != a) || (rating is { } r && i.Rating != r))
			.ToList();
		var ids = changing.Select(i => i.ImageId).ToList();
		if (ids.Count > 0)
		{
			await db.Images
				.Where(i => ids.Contains(i.ImageId))
				.ExecuteUpdateAsync(
					set =>
					{
						if (archived is { } a)
						{
							set.SetProperty(i => i.Archived, a);
						}

						if (rating is { } r)
						{
							set.SetProperty(i => i.Rating, r);
						}
					},
					cancellation);
		}

		await transaction.CommitAsync(cancellation);
		if (archived == true)
		{
			library.ImagesChanged(ids);
		}

		return new ChangedImagesResponse([
			.. changing
				.GroupBy(i => (Archived: archived is null ? null : (bool?)i.Archived, Rating: rating is null ? null : (Rating?)i.Rating))
				.OrderBy(g => g.Key.Archived)
				.ThenBy(g => g.Key.Rating)
				.Select(g => new ImagesBeforeResponse([.. g.Select(i => i.ImageId).Order()], g.Key.Archived, g.Key.Rating)),
		]);
	}

	public async Task<ImageSourceResponse> SetSourceAsync(string libraryId, int imageId, SetImageSourceRequest request, CancellationToken cancellation)
	{
		string? source = ImageSource.LinkIn(request.Source);
		if (source is null && !string.IsNullOrWhiteSpace(request.Source))
		{
			throw RefusedException.BadRequest(request.Source.Trim().Length > ImageSource.Longest
				? $"Couldn't save the source: it's longer than {ImageSource.Longest:N0} characters."
				: "Couldn't save the source: it needs to be a web address, starting with http:// or https://.");
		}

		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		int found = await db.Images
			.Where(i => i.ImageId == imageId)
			.ExecuteUpdateAsync(set => set.SetProperty(i => i.Source, source), cancellation);
		return found > 0 ? new ImageSourceResponse(source) : throw RefusedException.NotFound("Couldn't find that image.");
	}

	public async Task ShowInFolderAsync(string libraryId, int fileId, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		string? path = await db.Files
			.Where(f => f.FileId == fileId && !f.Missing)
			.Select(f => f.Path)
			.SingleOrDefaultAsync(cancellation);
		string full = library.FileOnDisk(path) ?? throw RefusedException.NotFound("Couldn't find that file.");
		await fileManager.ShowAsync(full);
	}

	[GeneratedRegex("^[0-9a-f]{64}$")]
	private static partial Regex Sha256();
}
