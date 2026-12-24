import { LibraryImage } from '@app/models/library-image';

export interface DuplicateFile {
	id: number;
	path: string;
	modified: string;
}

export interface Duplicate {
	image: LibraryImage;
	files: DuplicateFile[];
	suggested: number;
}

export interface KeptFiles {
	trashed: number[];
	warning: string | null;
}

export interface SimilarPair {
	images: LibraryImage[];
	suggested: number;
	alike: number;
}

export interface KeptSimilar {
	kept: number;
	deleted: number;
}
