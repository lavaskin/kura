using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Kura.Libraries;

public sealed class LibraryList(IOptions<KuraOptions> options, TimeProvider time, ILogger<LibraryList> logger)
{
	private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

	private readonly string _file = Path.Combine(options.Value.ConfigFolderOrDefault(), "libraries.json");

	public IReadOnlyList<LibraryEntry> Load()
	{
		if (!File.Exists(_file))
		{
			return [];
		}

		try
		{
			var saved = JsonSerializer.Deserialize<SavedList>(File.ReadAllText(_file), Json);
			return saved?.Libraries?.Where(entry => entry is { Id.Length: > 0, Path.Length: > 0 }).ToList() ?? [];
		}
		catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
		{
			SetAside(e);
			return [];
		}
	}

	public void Save(IReadOnlyList<LibraryEntry> libraries)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
		string next = $"{_file}.next";
		File.WriteAllText(next, JsonSerializer.Serialize(new SavedList(libraries), Json));
		File.Move(next, _file, overwrite: true);
	}

	private void SetAside(Exception unreadable)
	{
		string aside = $"{_file}.unreadable-{time.GetUtcNow():yyyyMMddHHmmss}";
		try
		{
			File.Move(_file, aside);
			logger.LogError(unreadable, "Couldn't read the list of libraries, so kura starts with none. The list is kept at {Aside}; adding a library again picks up its .kura folder as it was.", aside);
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			logger.LogError(unreadable, "Couldn't read the list of libraries at {File} or move it aside ({Reason}), so kura starts with none. Adding a library again picks up its .kura folder as it was.", _file, e.Message);
		}
	}

	private sealed record SavedList(IReadOnlyList<LibraryEntry>? Libraries);
}
