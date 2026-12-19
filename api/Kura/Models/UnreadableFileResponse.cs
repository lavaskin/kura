namespace Kura.Models;

public sealed record UnreadableFileResponse(int Id, string Path, string Reason, long Size, DateTime Modified, bool Ignored, bool Retryable);
