import { Library } from '@app/models/library';

export interface BackgroundWork {
	name: string;
	status: string;
	done: number;
	total: number;
	unit: string;
}

function collectWork<T>(
	libraries: readonly Library[],
	pick: (library: Library) => T | null,
	describe: (busy: T[]) => Pick<BackgroundWork, 'name' | 'status' | 'unit'>,
	done: (item: T) => number,
	total: (item: T) => number,
): BackgroundWork | null {
	const busy = libraries.flatMap((library) => pick(library) ?? []);
	if (busy.length === 0) return null;
	return {
		...describe(busy),
		done: busy.reduce((sum, item) => sum + done(item), 0),
		total: busy.reduce((sum, item) => sum + total(item), 0),
	};
}

function indexingWork(libraries: readonly Library[]): BackgroundWork | null {
	return collectWork(
		libraries,
		(library) => library.indexing,
		(busy) => ({
			name: 'Indexing',
			status: busy.some((indexing) => indexing.paused) ? 'Indexing paused at' : 'Indexing',
			unit: 'files',
		}),
		(indexing) => indexing.done,
		(indexing) => indexing.found,
	);
}

function importingWork(libraries: readonly Library[]): BackgroundWork | null {
	return collectWork(
		libraries,
		(library) => library.importing,
		() => ({ name: 'Importing from folders', status: 'Importing from folders:', unit: 'images' }),
		(importing) => importing.done,
		(importing) => importing.images,
	);
}

export function tidyingWork(libraries: readonly Library[]): BackgroundWork | null {
	return collectWork(
		libraries,
		(library) => library.tidying,
		(busy) => {
			const undoing = busy.every((tidying) => tidying.undoing);
			return { name: undoing ? 'Putting files back' : 'Tidying', status: undoing ? 'Putting files back:' : 'Tidying:', unit: 'files' };
		},
		(tidying) => tidying.done,
		(tidying) => tidying.files,
	);
}

function lookUpWork(libraries: readonly Library[]): BackgroundWork | null {
	return collectWork(
		libraries,
		(library) => library.lookingUp,
		() => ({ name: 'Looking up suggestions', status: 'Looking up suggestions:', unit: 'images' }),
		(lookingUp) => lookingUp.done,
		(lookingUp) => lookingUp.images,
	);
}

export function backgroundWork(libraries: readonly Library[]): BackgroundWork[] {
	return [indexingWork(libraries), importingWork(libraries), tidyingWork(libraries), lookUpWork(libraries)].filter(
		(work): work is BackgroundWork => work !== null,
	);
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
