namespace Kura.Models;

public sealed record RestoreImagesRequest(IReadOnlyList<int>? Ids);
