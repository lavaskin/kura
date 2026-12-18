namespace Kura.Models;

public sealed record SnapshotListResponse(string Folder, IReadOnlyList<SnapshotResponse> Snapshots);
