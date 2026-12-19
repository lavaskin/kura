using Kura.Data;
using Kura.Tags;
using Microsoft.EntityFrameworkCore;

namespace Kura.Folders;

public sealed record LastImportChoices(IReadOnlyDictionary<string, NameDecision> Names, IReadOnlyDictionary<string, ChosenGives> Corrections)
{
	public static readonly LastImportChoices None = new(new Dictionary<string, NameDecision>(), new Dictionary<string, ChosenGives>());
}

public static class LastImport
{
	public static async Task<LastImportChoices> ReadAsync(LibraryDb db, bool ratings, IReadOnlyDictionary<string, int> onDisk, CancellationToken cancellation)
	{
		var choices = await db.ImportChoices.AsNoTracking()
			.Include(c => c.Tags)
			.ThenInclude(t => t.Tag)
			.ToListAsync(cancellation);

		ChosenGives Gives(ImportChoice choice) => new(
			[.. choice.Tags.Select(t => new TypedTag(t.Tag!.Name, t.Tag.CategoryId))],
			ratings ? choice.Ratings : RatingSet.None,
			choice.Inbox);

		return new LastImportChoices(
			choices
				.Where(c => c.Kind == ImportChoiceKind.Name)
				.ToDictionary(c => c.Key, c => new NameDecision(c.Same, c.Same ? Gives(c) : null), StringComparer.Ordinal),
			choices
				.Where(c => c.Kind == ImportChoiceKind.Correction && onDisk.ContainsKey(c.Key))
				.ToDictionary(c => c.Key, Gives, StringComparer.Ordinal));
	}

	public static async Task SaveAsync(LibraryDb db, Review review, IReadOnlyDictionary<string, Tag> tags, CancellationToken cancellation)
	{
		await db.ImportChoices.ExecuteDeleteAsync(cancellation);
		db.ImportChoices.AddRange(review.Names
			.Where(n => n.Decided)
			.Select(n => Choice(ImportChoiceKind.Name, n.Key, n.Same, n.Same ? n.Gives : FolderGives.Nothing, tags)));
		db.ImportChoices.AddRange(review.Folders
			.Where(f => f.Origin == FolderOrigin.Corrected)
			.Select(f => Choice(ImportChoiceKind.Correction, f.Path, false, f.Gives, tags)));
	}

	private static ImportChoice Choice(ImportChoiceKind kind, string key, bool same, FolderGives gives, IReadOnlyDictionary<string, Tag> tags)
	{
		var choice = new ImportChoice { Kind = kind, Key = key, Same = same, Ratings = gives.Ratings, Inbox = gives.Inbox };
		choice.Tags.AddRange(gives.Tags.Select(t => new ImportChoiceTag { Tag = tags[t.Name] }));
		return choice;
	}
}
