namespace Kura.Models;

public sealed record ImportNameRequest(string? Name, bool Same, FolderGivesRequest? Gives);
