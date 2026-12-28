import { Library, LibraryFeatures } from '@app/models/library';

export function featuresOf(library: Library | null | undefined): LibraryFeatures {
	return { ratings: library?.ratings === true, suggestions: library?.suggestions === true };
}
