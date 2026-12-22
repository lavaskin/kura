namespace Kura.Models;

public sealed record SnapshotListResponse(
	string Folder,
	int DailyKept,
	int BeforeMigrationKept,
	int BeforeRestoreKept,
	SnapshotFailureResponse? DailyFailure,
	IReadOnlyList<SnapshotResponse> Snapshots);
