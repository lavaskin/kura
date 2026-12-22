namespace Kura.Models;

public sealed record StartAdditionRequest(IReadOnlyList<string>? Tags, bool Archive, bool MakeSet = false);
