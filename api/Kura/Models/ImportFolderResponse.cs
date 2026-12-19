using Kura.Folders;

namespace Kura.Models;

public sealed record ImportFolderResponse(string Path, string Name, int Depth, int Files, FolderGivesResponse Gives, FolderOrigin Origin);
