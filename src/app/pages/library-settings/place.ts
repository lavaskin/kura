import { LibraryCategories } from '@app/services/categories.service';

function possessive(name: string): string {
	return name.endsWith('s') ? `${name}'` : `${name}'s`;
}

export function placeOf(levels: readonly number[], categories: LibraryCategories): string | null {
	const names = levels.map((id) => categories.byId().get(id)?.name);
	const [first, second] = names;
	if (first === undefined || names.includes(undefined)) return null;
	const folder = `its ${possessive(first)} folder`;
	return second === undefined ? folder : `${folder}, with its ${possessive(second)} inside it`;
}
