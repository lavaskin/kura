namespace Kura.Models;

public sealed record AddedFileResponse(AddedOutcome Outcome, string Path, int? ImageId);
