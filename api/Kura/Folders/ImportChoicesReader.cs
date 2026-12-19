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
		for (int i = 0; i < decided.Count; i++)
		{
			var name = decided[i];
			string named = name.Name ?? throw RefusedException.Unreadable($"names[{i}].name");
			decisions[FolderReviewer.KeyOf(named)] = new NameDecision(
				name.Same,
				name.Gives is null ? null : Gives(name.Gives, $"every folder named {named}"));
		}

		return decisions;
	}

	public Dictionary<string, ChosenGives> Corrections(IReadOnlyList<ImportFolderRequest> folders, IReadOnlyDictionary<string, int> onDisk)
	{
		var corrections = new Dictionary<string, ChosenGives>(StringComparer.Ordinal);
		for (int i = 0; i < folders.Count; i++)
		{
			var folder = folders[i];
			string path = (folder.Path ?? throw RefusedException.Unreadable($"folders[{i}].path")).Trim('/');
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
