using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Kura.Libraries;

public sealed class LibraryList(IOptions<KuraOptions> options)
{
	private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

	private readonly string _file = Path.Combine(options.Value.ConfigFolderOrDefault(), "libraries.json");

	public IReadOnlyList<LibraryEntry> Load()
	{
		if (!File.Exists(_file))
		{
			return [];
		}

		var saved = JsonSerializer.Deserialize<SavedList>(File.ReadAllText(_file), Json);
		return saved?.Libraries ?? [];
	}

	public void Save(IReadOnlyList<LibraryEntry> libraries)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
		string next = $"{_file}.next";
		File.WriteAllText(next, JsonSerializer.Serialize(new SavedList(libraries), Json));
		File.Move(next, _file, overwrite: true);
	}

	private sealed record SavedList(IReadOnlyList<LibraryEntry> Libraries);
}
