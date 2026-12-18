namespace Kura.Models;

public sealed record SnapshotListResponse(
	string Folder,
	int DailyKept,
	int BeforeMigrationKept,
	SnapshotFailureResponse? DailyFailure,
	IReadOnlyList<SnapshotResponse> Snapshots);
