import { Category } from '@app/models/category';

export function folderLevelLabel(index: number): string {
	return index === 0 ? 'Top-level folders' : 'Folders inside those';
}

export function folderLevelsOf(categories: readonly Category[]): number[] {
	return categories
		.flatMap((category) => (category.folderLevel === null ? [] : [{ id: category.id, level: category.folderLevel }]))
		.sort((a, b) => a.level - b.level)
		.map((category) => category.id);
}
