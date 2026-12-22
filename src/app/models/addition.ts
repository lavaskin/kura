export interface AdditionChoices {
	tags: string[];
	archive: boolean;
	makeSet: boolean;
}

export interface Addition {
	id: number;
	folder: string;
	waiting: number;
}

export type AddedOutcome = 'added' | 'already' | 'waiting' | 'deletedBefore';

export interface AddedFile {
	outcome: AddedOutcome;
	path: string;
	imageId: number | null;
}
