import { Rating } from '@app/models/library-image';
import { TypedTag } from '@app/models/tag';

export interface FolderGives {
	tags: TypedTag[];
	ratings: Rating[];
	inbox: boolean;
}

export type FolderOrigin = 'suggested' | 'name' | 'corrected' | 'inInbox' | 'undecided' | 'inUndecided' | 'unsorted';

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
	decided: boolean;
	gives: FolderGives;
	suggested: FolderGives;
}

export interface ImportReview {
	levels: number[];
	nested: boolean;
	names: ImportName[];
	folders: ImportFolder[];
}

export interface NameChoice {
	same: boolean;
	gives: FolderGives | null;
}

export interface ImportChoices {
	levels: number[] | null;
	nested: boolean | null;
	names: ({ name: string } & NameChoice)[] | null;
	folders: { path: string; gives: FolderGives }[] | null;
	implications: boolean;
}

export interface FolderGivesRequest {
	tags: { name: string; categoryId: number | null }[];
	ratings: Rating[];
	inbox: boolean;
}

export interface ImportRequest {
	levels: number[] | null;
	nested: boolean | null;
	names: { name: string; same: boolean; gives: FolderGivesRequest | null }[] | null;
	folders: { path: string; gives: FolderGivesRequest }[] | null;
	implications: boolean;
}
