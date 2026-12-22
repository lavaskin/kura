export interface TidyFolder {
	path: string;
	files: number;
}

export interface TidyRename {
	tagId: number;
	from: string;
	to: string;
	files: number;
	alias: string;
	cantKeep: string | null;
}

export interface TidyPlan {
	files: number;
	folders: number;
	renames: TidyRename[];
	newFolders: string[];
	inTheWay: string[];
	removedFolders: string[];
	gaining: TidyFolder[];
	losing: TidyFolder[];
	retrying: boolean;
	flattensRatings: boolean;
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
