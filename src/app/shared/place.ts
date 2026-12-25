import { LibraryCategories } from '@app/services/categories.service';
import { categoryWords } from '@app/shared/tags';

function possessive(name: string): string {
	return name.endsWith('s') ? `${name}'` : `${name}'s`;
}

export function placeOf(levels: readonly number[], categories: LibraryCategories, fallback: number | null): string {
	const wordsOf = (id: number): string | undefined => {
		const category = categories.byId().get(id);
		return category && categoryWords(category.name);
	};
	const names = levels.map(wordsOf);
	const [first, second] = names;
	if (first === undefined || names.includes(undefined)) return 'its place';
	const folder = `its ${possessive(first)} folder`;
	const place = second === undefined ? folder : `${folder}, with its ${possessive(second)} inside it`;
	const otherwise = fallback === null ? undefined : wordsOf(fallback);
	return `its place: ${otherwise === undefined ? place : `${place}, or its ${possessive(otherwise)} when it has no other`}`;
}
