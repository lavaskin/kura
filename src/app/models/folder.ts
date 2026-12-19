import { Rating } from '@app/models/library-image';

export interface TypedTag {
	id: number | null;
	name: string;
	categoryId: number;
}

export interface FolderGives {
	tags: TypedTag[];
	ratings: Rating[];
	inbox: boolean;
}

export type FolderOrigin = 'suggested' | 'name' | 'corrected' | 'inInbox';

export interface ImportFolder {
	path: string;
	name: string;
	depth: number;
	files: number;
	gives: FolderGives;
	origin: FolderOrigin;
}

export interface ImportName {
	name: string;
	folders: number;
	same: boolean;
	gives: FolderGives;
}

export interface ImportReview {
	levels: number[];
	nested: boolean;
	names: ImportName[];
	folders: ImportFolder[];
}

export interface ImportChoices {
	levels: number[] | null;
	nested: boolean | null;
	names: { name: string; same: boolean; gives: FolderGives | null }[];
	folders: { path: string; gives: FolderGives }[];
	implications: boolean;
}
