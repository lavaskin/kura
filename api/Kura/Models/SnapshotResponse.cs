namespace Kura.Models;

public sealed record SnapshotResponse(string FileName, SnapshotKind Kind, DateTime MadeAt, long Size, bool Upgrades);
