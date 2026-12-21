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

export interface DuplicateList {
	duplicates: Duplicate[];
	hidden: number;
}

export interface KeptFiles {
	trashed: number[];
	warning: string | null;
}
