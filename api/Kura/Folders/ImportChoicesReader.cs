using Kura.Data;
using Kura.Http;
using Kura.Models;
using Kura.Tags;

namespace Kura.Folders;

public sealed class ImportChoicesReader(LibrarySettings settings, IReadOnlySet<int> categories, TagNames names, string refusal)
{
	public List<int> Levels(IReadOnlyList<int> chosen)
	{
		if (chosen.Distinct().Count() != chosen.Count)
		{
			throw Refused("a category can only be one folder level.");
		}

		if (!chosen.All(categories.Contains))
		{
			throw LibraryTags.NoSuchCategory(refusal);
		}

		return [.. chosen];
	}

	public Dictionary<string, NameDecision> Names(IReadOnlyList<ImportNameRequest> decided)
	{
		var decisions = new Dictionary<string, NameDecision>(StringComparer.Ordinal);
		foreach (var name in decided.Where(name => name.Name is not null))
		{
			decisions[FolderReviewer.KeyOf(name.Name!)] = new NameDecision(
				name.Same,
				name.Gives is null ? null : Gives(name.Gives, $"every folder named {name.Name}"));
		}

		return decisions;
	}

	public Dictionary<string, ChosenGives> Corrections(IReadOnlyList<ImportFolderRequest> folders, IReadOnlyDictionary<string, int> onDisk)
	{
		var corrections = new Dictionary<string, ChosenGives>(StringComparer.Ordinal);
		foreach (var folder in folders)
		{
			string path = (folder.Path ?? "").Trim('/');
			if (!onDisk.ContainsKey(path))
			{
				throw Refused($"there's no folder {path} in this library.");
			}

			corrections[path] = Gives(folder.Gives, path == LibraryFolders.Root ? "the library's own folder" : path);
		}

		return corrections;
	}

	private ChosenGives Gives(FolderGivesRequest? gives, string subject)
	{
		var ratings = gives?.Ratings ?? [];
		if (ratings.Contains(Rating.Unrated))
		{
			throw Refused($"{subject} can only be rated general, sensitive, questionable or explicit.");
		}

		if (ratings.Count > 0 && !settings.Ratings)
		{
			throw RefusedException.Conflict($"{refusal}: ratings are off in this library. Turn them on in its settings.");
		}

		var tags = new List<TypedTag>();
		foreach (var tag in gives?.Tags ?? [])
		{
			var typed = names.Read(tag.Name, refusal);
			if (tag.CategoryId is { } id && !categories.Contains(id))
			{
				throw LibraryTags.NoSuchCategory(refusal);
			}

			tags.Add(typed with { CategoryId = typed.CategoryId ?? tag.CategoryId });
		}

		return new ChosenGives(tags, Ratings.SetOf(ratings), gives?.Inbox ?? false);
	}

	private RefusedException Refused(string why) => RefusedException.BadRequest($"{refusal}: {why}");
}
