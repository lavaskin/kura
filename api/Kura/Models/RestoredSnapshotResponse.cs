namespace Kura.Models;

public sealed record RestoredSnapshotResponse(LibraryResponse Library, string? Replaced, string? MovedAside);
