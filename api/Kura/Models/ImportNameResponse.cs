namespace Kura.Models;

public sealed record ImportNameResponse(string Name, int Folders, bool Same, bool Decided, FolderGivesResponse Gives, FolderGivesResponse Suggested);
