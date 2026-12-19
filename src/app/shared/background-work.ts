import { Importing, Indexing } from '@app/models/library';

export interface BackgroundWork {
	name: string;
	doing: string;
	done: number;
	total: number;
	things: string;
}

export function indexingWork(busy: readonly Indexing[]): BackgroundWork | null {
	if (busy.length === 0) return null;
	return {
		name: 'Indexing',
		doing: busy.some((indexing) => indexing.paused) ? 'Indexing paused at' : 'Indexing',
		done: busy.reduce((total, indexing) => total + indexing.done, 0),
		total: busy.reduce((total, indexing) => total + indexing.found, 0),
		things: 'files',
	};
}

export function importingWork(busy: readonly Importing[]): BackgroundWork | null {
	if (busy.length === 0) return null;
	return {
		name: 'Importing from folders',
		doing: 'Importing from folders:',
		done: busy.reduce((total, importing) => total + importing.done, 0),
		total: busy.reduce((total, importing) => total + importing.images, 0),
		things: 'images',
	};
}
