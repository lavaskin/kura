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

export type LookUpFrom = 'inbox' | 'all';

export interface LookingUp {
	done: number;
	images: number;
}

export interface LastLookUp {
	images: number;
	found: number;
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
	similarCount: number;
	similarAlike: number;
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
	restoredAt: string | null;
	importError: string | null;
	indexingError: string | null;
	tidyError: string | null;
	suggestions: boolean;
	lookUpFrom: LookUpFrom;
	lookUpAutomatically: boolean;
	suggestExistingOnly: boolean;
	lookingUp: LookingUp | null;
	lastLookUp: LastLookUp | null;
	lookUpError: string | null;
}

export type LibraryFeatures = Pick<Library, 'ratings' | 'suggestions'>;

export interface FolderLevelChoices {
	levels: number[];
	nested: boolean;
	fallback: number | null;
}

export interface LibraryChange {
	ratings?: boolean;
	keepSorted?: boolean;
	similarAlike?: number;
	suggestions?: boolean;
	lookUpFrom?: LookUpFrom;
	lookUpAutomatically?: boolean;
	suggestExistingOnly?: boolean;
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

export type SnapshotKind = 'daily' | 'beforeMigration' | 'beforeRestore';

export interface Snapshot {
	fileName: string;
	kind: SnapshotKind;
	madeAt: string;
	size: number;
	upgrades: boolean;
}

export interface SnapshotFailure {
	day: string;
	reason: string;
}

export interface SnapshotList {
	folder: string;
	dailyKept: number;
	beforeMigrationKept: number;
	beforeRestoreKept: number;
	dailyFailure: SnapshotFailure | null;
	snapshots: Snapshot[];
}

export interface RestoredSnapshot {
	library: Library;
	replaced: string | null;
	movedAside: string | null;
}
