namespace Kura.Models;

public sealed record UnmovedFileResponse(int FileId, string Path, string To, string Reason);
