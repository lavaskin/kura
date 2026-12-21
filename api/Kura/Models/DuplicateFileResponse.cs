namespace Kura.Models;

public sealed record DuplicateFileResponse(int Id, string Path, DateTime Modified);
