export interface TidyFolder {
	path: string;
	files: number;
}

export interface TidyPlan {
	files: number;
	folders: number;
	newFolders: string[];
	removedFolders: string[];
	gaining: TidyFolder[];
	losing: TidyFolder[];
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
	levels: number[];
	plan: TidyPlan;
	last: LastTidy | null;
	unmoved: UnmovedFile[];
}
