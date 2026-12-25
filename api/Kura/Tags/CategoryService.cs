using Kura.Data;
using Kura.Folders;
using Kura.Http;
using Kura.Libraries;
using Kura.Models;
using Microsoft.EntityFrameworkCore;

namespace Kura.Tags;

public sealed class CategoryService(LibraryService libraries)
{
	public async Task<IReadOnlyList<CategoryResponse>> ListAsync(string libraryId, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		return await ListAsync(db, cancellation);
	}

	public async Task<IReadOnlyList<CategoryResponse>> AddAsync(string libraryId, AddCategoryRequest request, CancellationToken cancellation)
	{
		const string Refusal = "Couldn't add the category";
		string name = TagNames.Normalise(request.Name);
		Refuse(TagNames.WhyNotCategoryName(name), Refusal);
		var colour = Chosen(request.Colour, Refusal) ?? throw RefusedException.BadRequest($"{Refusal}: choose its colour.");

		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		await RefuseIfTakenAsync(db, name, Refusal, cancellation);
		await DropUnsearchableSuggestionsAsync(db, name, cancellation);
		int position = await db.Categories.CountAsync(cancellation);
		db.Categories.Add(new Category { Name = name, Colour = colour, Position = position });
		await db.SaveChangesAsync(cancellation);
		await transaction.CommitAsync(cancellation);
		return await ListAsync(db, cancellation);
	}

	public async Task<IReadOnlyList<CategoryResponse>> ChangeAsync(
		string libraryId,
		int categoryId,
		ChangeCategoryRequest request,
		CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		var category = await FindAsync(db, categoryId, cancellation);
		string refusal = $"Couldn't change {category.Name}";
		var colour = Chosen(request.Colour, refusal);
		if (request.Name is not null)
		{
			await RenameAsync(db, category, TagNames.Normalise(request.Name), cancellation);
		}

		category.Colour = colour ?? category.Colour;
		if (request.Default is { } isDefault)
		{
			var settings = await db.Settings.SingleAsync(cancellation);
			if (isDefault)
			{
				settings.DefaultCategoryId = categoryId;
			}
			else if (settings.DefaultCategoryId == categoryId)
			{
				throw RefusedException.Conflict($"{refusal}: make another category the default instead.");
			}
		}

		if (request.Position is { } position)
		{
			var ordered = await db.Categories.OrderBy(c => c.Position).ToListAsync(cancellation);
			ordered.Remove(category);
			ordered.Insert(Math.Clamp(position, 0, ordered.Count), category);
			Renumber(ordered);
		}

		await db.SaveChangesAsync(cancellation);
		await transaction.CommitAsync(cancellation);
		return await ListAsync(db, cancellation);
	}

	public async Task<IReadOnlyList<CategoryResponse>> DeleteAsync(string libraryId, int categoryId, int? moveTagsTo, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		string refusal = $"Couldn't delete {await NameAsync(library, categoryId, cancellation)}";
		return await library.Gate.ChangeCategoriesAsync(library, refusal, () => GivesPlacesAsync(library, categoryId, cancellation), async () =>
		{
			await using var db = library.OpenDb();
			await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
			var category = await FindAsync(db, categoryId, cancellation);
			if (await db.Categories.CountAsync(cancellation) == 1)
			{
				throw RefusedException.Conflict($"{refusal}: it's the library's only category.");
			}

			var settings = await db.Settings.SingleAsync(cancellation);
			int defaultId = settings.DefaultCategoryId;
			if (defaultId == categoryId)
			{
				throw RefusedException.Conflict($"{refusal}: it's the default category. Make another category the default first.");
			}

			bool wasFallback = settings.FallbackCategoryId == categoryId;
			int to = moveTagsTo ?? defaultId;
			if (to == categoryId)
			{
				throw RefusedException.BadRequest($"{refusal}: choose another category for its tags.");
			}

			if (!await db.Categories.AnyAsync(c => c.CategoryId == to, cancellation))
			{
				throw RefusedException.BadRequest($"{refusal}: there's no such category to move its tags to.");
			}

			var changed = await db.ImageTags.Where(t => t.Tag!.CategoryId == categoryId).Select(t => t.ImageId).Distinct().ToListAsync(cancellation);
			await db.Tags
				.Where(t => t.CategoryId == categoryId)
				.ExecuteUpdateAsync(set => set.SetProperty(t => t.CategoryId, to), cancellation);
			db.Categories.Remove(category);
			var others = await db.Categories.Where(c => c.CategoryId != categoryId).OrderBy(c => c.Position).ToListAsync(cancellation);
			Renumber(others);
			FolderLevels.Apply(
				others,
				settings,
				[.. others.Where(c => c.FolderLevel != null).OrderBy(c => c.FolderLevel).Select(c => c.CategoryId)],
				settings.NestedLevels,
				wasFallback ? null : settings.FallbackCategoryId);
			await db.SaveChangesAsync(cancellation);
			await transaction.CommitAsync(cancellation);
			if (category.FolderLevel is not null || wasFallback)
			{
				await library.SetKeepSortedAsync(false, cancellation);
				await library.RefreshLevelsAsync(db, cancellation);
			}
			else
			{
				library.ImagesChanged(changed);
			}

			return await ListAsync(db, cancellation);
		}, cancellation);
	}

	public async Task<IReadOnlyList<CategoryResponse>> SaveFolderLevelsAsync(
		string libraryId,
		FolderLevelsRequest request,
		CancellationToken cancellation)
	{
		const string Refusal = "Couldn't save the folder levels";
		var levels = request.Levels ?? throw RefusedException.Unreadable("levels");
		bool nested = request.Nested ?? throw RefusedException.Unreadable("nested");
		if (levels.Distinct().Count() != levels.Count)
		{
			throw RefusedException.BadRequest($"{Refusal}: a category can only be one folder level.");
		}

		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		return await library.Gate.ChangeCategoriesAsync(library, Refusal, () => Task.FromResult(true), async () =>
		{
			await using var db = library.OpenDb();
			await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
			var categories = await db.Categories.ToDictionaryAsync(c => c.CategoryId, cancellation);
			if (!levels.All(categories.ContainsKey) || (request.Fallback is { } chosen && !categories.ContainsKey(chosen)))
			{
				throw LibraryTags.NoSuchCategory(Refusal);
			}

			if (request.Fallback is { } fallback && levels.Contains(fallback))
			{
				throw RefusedException.BadRequest($"{Refusal}: {categories[fallback].Name} is a folder level, so it can't be the fallback category too.");
			}

			bool changed = FolderLevels.Apply(categories.Values, await db.Settings.SingleAsync(cancellation), levels, nested, request.Fallback);
			await db.SaveChangesAsync(cancellation);
			await transaction.CommitAsync(cancellation);
			if (changed)
			{
				await library.SetKeepSortedAsync(false, cancellation);
			}

			await library.RefreshLevelsAsync(db, cancellation);
			return await ListAsync(db, cancellation);
		}, cancellation);
	}

	public async Task<IReadOnlyList<CategoryResponse>> AddPrefixAsync(
		string libraryId,
		int categoryId,
		AddPrefixRequest request,
		CancellationToken cancellation)
	{
		const string Refusal = "Couldn't add the prefix";
		string prefix = TagNames.Normalise(request.Name);
		Refuse(TagNames.WhyNotPrefix(prefix), Refusal);

		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		var category = await FindAsync(db, categoryId, cancellation);
		if (prefix == category.Name)
		{
			throw RefusedException.BadRequest($"{Refusal}: {prefix} is the category's own name, which is always one of its prefixes.");
		}

		if (!await db.CategoryPrefixes.AnyAsync(p => p.Name == prefix && p.CategoryId == categoryId, cancellation))
		{
			await RefuseIfTakenAsync(db, prefix, Refusal, cancellation);
			await DropUnsearchableSuggestionsAsync(db, prefix, cancellation);
			db.CategoryPrefixes.Add(new CategoryPrefix { Name = prefix, CategoryId = categoryId });
			await db.SaveChangesAsync(cancellation);
		}

		await transaction.CommitAsync(cancellation);
		return await ListAsync(db, cancellation);
	}

	public async Task<IReadOnlyList<CategoryResponse>> RemovePrefixAsync(
		string libraryId,
		int categoryId,
		string? name,
		CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await FindAsync(db, categoryId, cancellation);
		string prefix = TagNames.Normalise(name);
		await db.CategoryPrefixes.Where(p => p.CategoryId == categoryId && p.Name == prefix).ExecuteDeleteAsync(cancellation);
		return await ListAsync(db, cancellation);
	}

	private static async Task<string> NameAsync(Library library, int categoryId, CancellationToken cancellation)
	{
		await using var db = library.OpenDb();
		return (await FindAsync(db, categoryId, cancellation)).Name;
	}

	private static async Task<bool> GivesPlacesAsync(Library library, int categoryId, CancellationToken cancellation)
	{
		await using var db = library.OpenDb();
		return await db.Categories.AnyAsync(c => c.CategoryId == categoryId && c.FolderLevel != null, cancellation)
			|| await db.Settings.AnyAsync(s => s.FallbackCategoryId == categoryId, cancellation);
	}

	private static async Task RenameAsync(LibraryDb db, Category category, string name, CancellationToken cancellation)
	{
		string refusal = $"Couldn't rename {category.Name}";
		Refuse(TagNames.WhyNotCategoryName(name), refusal);
		if (name == category.Name)
		{
			return;
		}

		var own = await db.CategoryPrefixes.SingleOrDefaultAsync(p => p.Name == name && p.CategoryId == category.CategoryId, cancellation);
		if (own is null)
		{
			await RefuseIfTakenAsync(db, name, refusal, cancellation);
			await DropUnsearchableSuggestionsAsync(db, name, cancellation);
		}
		else
		{
			db.CategoryPrefixes.Remove(own);
		}

		category.Name = name;
	}

	private static async Task RefuseIfTakenAsync(LibraryDb db, string prefix, string refusal, CancellationToken cancellation)
	{
		if (await db.Categories.AnyAsync(c => c.Name == prefix, cancellation))
		{
			throw RefusedException.Conflict($"{refusal}: there's already a category called {prefix}.");
		}

		if (await db.CategoryPrefixes.Where(p => p.Name == prefix).Select(p => p.Category!.Name).SingleOrDefaultAsync(cancellation) is { } other)
		{
			throw RefusedException.Conflict($"{refusal}: {prefix} is already a prefix of {other}.");
		}

		string start = $"{prefix}:";
		if (await db.Tags.Where(t => t.Name.StartsWith(start)).OrderBy(t => t.Name).Select(t => t.Name).FirstOrDefaultAsync(cancellation) is { } tag)
		{
			throw RefusedException.Conflict($"{refusal}: the tag {tag} starts with {start}, so typing it would mean {tag[start.Length..]} in that category.");
		}

		if (await db.TagAliases
				.Where(a => a.Name.StartsWith(start))
				.OrderBy(a => a.Name)
				.Select(a => new { a.Name, Tag = a.Tag!.Name })
				.FirstOrDefaultAsync(cancellation) is { } alias)
		{
			throw RefusedException.Conflict(
				$"{refusal}: {alias.Name}, an alias of {alias.Tag}, starts with {start}, so typing it would mean {alias.Name[start.Length..]} in that category.");
		}
	}

	private static Task DropUnsearchableSuggestionsAsync(LibraryDb db, string prefix, CancellationToken cancellation)
	{
		string start = $"{prefix}:";
		return db.SuggestedTags.Where(s => s.Name.StartsWith(start)).ExecuteDeleteAsync(cancellation);
	}

	private static async Task<IReadOnlyList<CategoryResponse>> ListAsync(LibraryDb db, CancellationToken cancellation)
	{
		int defaultId = await db.DefaultCategoryIdAsync(cancellation);
		var categories = await db.Categories
			.OrderBy(c => c.Position)
			.Select(c => new
			{
				c.CategoryId,
				c.Name,
				c.Colour,
				Prefixes = c.Prefixes.Select(p => p.Name).ToList(),
				Tags = db.Tags.Count(t => t.CategoryId == c.CategoryId),
				c.FolderLevel,
			})
			.ToListAsync(cancellation);
		return
		[
			.. categories.Select(c => new CategoryResponse(
				c.CategoryId,
				c.Name,
				c.Colour,
				[.. c.Prefixes.Order(StringComparer.Ordinal)],
				c.CategoryId == defaultId,
				c.Tags,
				c.FolderLevel)),
		];
	}

	private static async Task<Category> FindAsync(LibraryDb db, int categoryId, CancellationToken cancellation) =>
		await db.Categories.SingleOrDefaultAsync(c => c.CategoryId == categoryId, cancellation)
		?? throw RefusedException.NotFound("Couldn't find that category.");

	private static CategoryColour? Chosen(CategoryColour? colour, string refusal) =>
		colour is { } chosen && !Enum.IsDefined(chosen) ? throw RefusedException.BadRequest($"{refusal}: that isn't one of kura's colours.") : colour;

	private static void Renumber(List<Category> ordered)
	{
		for (int i = 0; i < ordered.Count; i++)
		{
			ordered[i].Position = i;
		}
	}

	private static void Refuse(string? why, string refusal)
	{
		if (why is not null)
		{
			throw RefusedException.BadRequest($"{refusal}: {why}");
		}
	}
}
