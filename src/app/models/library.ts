export type LibraryState = 'opening' | 'ready' | 'unavailable';

export interface Indexing {
	done: number;
	found: number;
	paused: boolean;
}

export interface Library {
	id: string;
	name: string;
	path: string;
	state: LibraryState;
	error: string | null;
	imageCount: number;
	unreadableCount: number;
	indexing: Indexing | null;
	newestImageId: number;
}

export interface UnreadableFile {
	path: string;
	reason: string;
}
