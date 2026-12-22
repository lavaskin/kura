import { LibraryCategories } from '@app/services/categories.service';

function possessive(name: string): string {
	return name.endsWith('s') ? `${name}'` : `${name}'s`;
}

export function placeOf(levels: readonly number[], categories: LibraryCategories, fallback: number | null): string {
	const names = levels.map((id) => categories.byId().get(id)?.name);
	const [first, second] = names;
	if (first === undefined || names.includes(undefined)) return 'its place';
	const folder = `its ${possessive(first)} folder`;
	const place = second === undefined ? folder : `${folder}, with its ${possessive(second)} inside it`;
	const otherwise = fallback === null ? undefined : categories.byId().get(fallback)?.name;
	return `its place: ${otherwise === undefined ? place : `${place}, or its ${possessive(otherwise)} when it has no other`}`;
}
