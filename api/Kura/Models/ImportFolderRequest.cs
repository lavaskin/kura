namespace Kura.Models;

public sealed record ImportFolderRequest(string? Path, FolderGivesRequest? Gives);
