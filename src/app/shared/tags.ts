import { Category, CategoryColour } from '@app/models/category';
import { Rating } from '@app/models/library-image';
import { ImageTag } from '@app/models/tag';

export const TAG_COLOURS = [
	'orange',
	'yellow',
	'lime',
	'green',
	'teal',
	'cyan',
	'blue',
	'indigo',
	'purple',
	'pink',
] as const satisfies readonly CategoryColour[];

export const COLOUR_LABELS: Record<CategoryColour, string> = {
	orange: 'Orange',
	yellow: 'Yellow',
	lime: 'Lime',
	green: 'Green',
	teal: 'Teal',
	cyan: 'Cyan',
	blue: 'Blue',
	indigo: 'Indigo',
	purple: 'Purple',
	pink: 'Pink',
};

export const COLOUR_TEXT: Record<CategoryColour, string> = {
	orange: 'text-tag-orange',
	yellow: 'text-tag-yellow',
	lime: 'text-tag-lime',
	green: 'text-tag-green',
	teal: 'text-tag-teal',
	cyan: 'text-tag-cyan',
	blue: 'text-tag-blue',
	indigo: 'text-tag-indigo',
	purple: 'text-tag-purple',
	pink: 'text-tag-pink',
};

export const COLOUR_SWATCHES: Record<CategoryColour, string> = {
	orange: 'bg-tag-orange',
	yellow: 'bg-tag-yellow',
	lime: 'bg-tag-lime',
	green: 'bg-tag-green',
	teal: 'bg-tag-teal',
	cyan: 'bg-tag-cyan',
	blue: 'bg-tag-blue',
	indigo: 'bg-tag-indigo',
	purple: 'bg-tag-purple',
	pink: 'bg-tag-pink',
};

export function normaliseName(typed: string): string {
	return typed.trim().toLowerCase().replace(/\s+/g, '_');
}

export function nameWithoutPrefix(typed: string, categories: readonly Pick<Category, 'name' | 'prefixes'>[]): string {
	const colon = typed.indexOf(':');
	const prefix = normaliseName(typed.slice(0, Math.max(colon, 0)));
	const prefixed = categories.some((category) => category.name === prefix || category.prefixes.includes(prefix));
	return normaliseName(prefixed ? typed.slice(colon + 1) : typed);
}

export function categoryWords(name: string): string {
	return name.replaceAll('_', ' ');
}

export function categoryLabel(name: string): string {
	const words = categoryWords(name);
	return words.charAt(0).toUpperCase() + words.slice(1);
}

export function comesOff(tag: ImageTag): boolean {
	return tag.source !== null && tag.impliedBy.length === 0;
}

export interface TagGroup<T> {
	categoryId: number;
	label: string;
	tags: T[];
}

export function tagGroups<T extends { categoryId: number }>(tags: readonly T[], label: (categoryId: number) => string): TagGroup<T>[] {
	const groups: TagGroup<T>[] = [];
	for (const tag of tags) {
		const last = groups.at(-1);
		if (last?.categoryId === tag.categoryId) {
			last.tags.push(tag);
		} else {
			groups.push({ categoryId: tag.categoryId, label: label(tag.categoryId), tags: [tag] });
		}
	}
	return groups;
}

export const RATINGS = ['general', 'sensitive', 'questionable', 'explicit'] as const satisfies readonly Rating[];

export const RATING_LABELS: Record<Rating, string> = {
	unrated: 'Unrated',
	general: 'General',
	sensitive: 'Sensitive',
	questionable: 'Questionable',
	explicit: 'Explicit',
};

export function ratingsLabel(ratings: readonly Rating[]): string {
	const words = RATINGS.filter((rating) => ratings.includes(rating)).map((rating) => RATING_LABELS[rating].toLowerCase());
	if (words.length === 0) return '';
	const joined = words.length === 1 ? words[0] : `${words.slice(0, -1).join(', ')} or ${words[words.length - 1]}`;
	return joined.charAt(0).toUpperCase() + joined.slice(1);
}
