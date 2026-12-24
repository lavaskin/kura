import { Library } from '@app/models/library';

export interface BackgroundWork {
	name: string;
	status: string;
	done: number;
	total: number;
	unit: string;
}

export function indexingWork(libraries: readonly Library[]): BackgroundWork | null {
	const busy = libraries.flatMap((library) => library.indexing ?? []);
	if (busy.length === 0) return null;
	return {
		name: 'Indexing',
		status: busy.some((indexing) => indexing.paused) ? 'Indexing paused at' : 'Indexing',
		done: busy.reduce((total, indexing) => total + indexing.done, 0),
		total: busy.reduce((total, indexing) => total + indexing.found, 0),
		unit: 'files',
	};
}

export function importingWork(libraries: readonly Library[]): BackgroundWork | null {
	const busy = libraries.flatMap((library) => library.importing ?? []);
	if (busy.length === 0) return null;
	return {
		name: 'Importing from folders',
		status: 'Importing from folders:',
		done: busy.reduce((total, importing) => total + importing.done, 0),
		total: busy.reduce((total, importing) => total + importing.images, 0),
		unit: 'images',
	};
}

export function tidyingWork(libraries: readonly Library[]): BackgroundWork | null {
	const busy = libraries.flatMap((library) => library.tidying ?? []);
	if (busy.length === 0) return null;
	const undoing = busy.every((tidying) => tidying.undoing);
	return {
		name: undoing ? 'Putting files back' : 'Tidying',
		status: undoing ? 'Putting files back:' : 'Tidying:',
		done: busy.reduce((total, tidying) => total + tidying.done, 0),
		total: busy.reduce((total, tidying) => total + tidying.files, 0),
		unit: 'files',
	};
}

export function lookUpWork(libraries: readonly Library[]): BackgroundWork | null {
	const busy = libraries.flatMap((library) => library.lookingUp ?? []);
	if (busy.length === 0) return null;
	return {
		name: 'Looking up suggestions',
		status: 'Looking up suggestions:',
		done: busy.reduce((total, lookingUp) => total + lookingUp.done, 0),
		total: busy.reduce((total, lookingUp) => total + lookingUp.images, 0),
		unit: 'images',
	};
}

export type FailedWork = 'indexing' | 'import' | 'tidy' | 'lookUp';

export interface BackgroundFailure {
	library: Library;
	work: FailedWork;
	error: string;
}

export function backgroundFailures(libraries: readonly Library[]): BackgroundFailure[] {
	return libraries.flatMap((library) => {
		if (library.state !== 'ready') return [];
		const failures: BackgroundFailure[] = [];
		if (library.indexingError) failures.push({ library, work: 'indexing', error: library.indexingError });
		if (library.importError) failures.push({ library, work: 'import', error: library.importError });
		if (library.tidyError) failures.push({ library, work: 'tidy', error: library.tidyError });
		if (library.lookUpError) failures.push({ library, work: 'lookUp', error: library.lookUpError });
		return failures;
	});
}
