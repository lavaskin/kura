export interface Addition {
	id: number;
	folder: string;
}

export type AddedOutcome = 'added' | 'already' | 'deletedBefore';

export interface AddedFile {
	outcome: AddedOutcome;
	path: string;
	imageId: number | null;
}
