export type LibraryState = 'opening' | 'ready' | 'unavailable';

export interface Indexing {
	done: number;
	found: number;
	paused: boolean;
}

export interface Importing {
	done: number;
	images: number;
}

export interface Tidying {
	done: number;
	files: number;
	undoing: boolean;
}

export interface Library {
	id: string;
	name: string;
	path: string;
	state: LibraryState;
	error: string | null;
	imageCount: number;
	unreadableCount: number;
	ignoredCount: number;
	duplicateCount: number;
	indexing: Indexing | null;
	indexedAt: string | null;
	newestImageId: number;
	ratings: boolean;
	importing: Importing | null;
	importedAt: string | null;
	keepSorted: boolean;
	tidiedAt: string | null;
	tidying: Tidying | null;
	unmovedCount: number;
	levels: number[];
	nestedLevels: boolean;
	fallbackCategoryId: number | null;
	movedAt: string | null;
	importError: string | null;
	indexingError: string | null;
	tidyError: string | null;
}

export interface FolderLevelChoices {
	levels: number[];
	nested: boolean;
	fallback: number | null;
}

export interface LibraryChange {
	ratings?: boolean;
	keepSorted?: boolean;
}

export interface ChosenFolder {
	path: string | null;
}

export interface UnreadableFile {
	id: number;
	path: string;
	reason: string;
	size: number;
	modified: string;
	ignored: boolean;
	retryable: boolean;
}

export type SnapshotKind = 'daily' | 'beforeMigration';

export interface Snapshot {
	fileName: string;
	kind: SnapshotKind;
	madeAt: string;
	size: number;
}

export interface SnapshotFailure {
	day: string;
	reason: string;
}

export interface SnapshotList {
	folder: string;
	dailyKept: number;
	beforeMigrationKept: number;
	dailyFailure: SnapshotFailure | null;
	snapshots: Snapshot[];
}
