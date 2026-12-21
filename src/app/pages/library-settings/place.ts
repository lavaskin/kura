import { LibraryCategories } from '@app/services/categories.service';

function possessive(name: string): string {
	return name.endsWith('s') ? `${name}'` : `${name}'s`;
}

export function placeOf(levels: readonly number[], categories: LibraryCategories): string {
	const names = levels.map((id) => categories.byId().get(id)?.name);
	const [first, second] = names;
	if (first === undefined || names.includes(undefined)) return 'its place';
	const folder = `its ${possessive(first)} folder`;
	return `its place: ${second === undefined ? folder : `${folder}, with its ${possessive(second)} inside it`}`;
}
