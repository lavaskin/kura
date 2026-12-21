export interface TidyFolder {
	path: string;
	files: number;
}

export interface TidyPlan {
	files: number;
	folders: number;
	newFolders: string[];
	inTheWay: string[];
	removedFolders: string[];
	gaining: TidyFolder[];
	losing: TidyFolder[];
	retrying: boolean;
}

export interface LastTidy {
	at: string;
	files: number;
}

export interface UnmovedFile {
	fileId: number;
	path: string;
	to: string;
	reason: string;
}

export interface TidySummary {
	plan: TidyPlan;
	last: LastTidy | null;
	unmoved: UnmovedFile[];
}
