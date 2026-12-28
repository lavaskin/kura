import { LibraryFeatures } from '@app/models/library';
import { MEDIA_LABELS, MEDIA_TYPES, SORT_LABELS } from '@app/shared/browse-query';
import { ORDERS } from '@app/shared/search';
import { RATING_LABELS, RATINGS } from '@app/shared/tags';

export interface TermCompletion {
	term: string;
	label: string;
	finished: boolean;
}

interface Choice {
	value: string;
	label: string;
}

interface KeyedTerm {
	key: string;
	label: string;
	values?: readonly Choice[];
	commas?: boolean;
	hint?: string;
}

const KEYED: readonly KeyedTerm[] = [
	{
		key: 'rating',
		label: 'Rated',
		values: [...RATINGS.map((rating) => ({ value: rating, label: RATING_LABELS[rating] })), { value: 'none', label: RATING_LABELS.unrated }],
		commas: true,
	},
	{
		key: 'type',
		label: 'Pictures, animations or videos',
		values: MEDIA_TYPES.map((type) => ({ value: type, label: MEDIA_LABELS[type] })),
		commas: true,
	},
	{ key: 'width', label: 'Width in pixels', hint: 'A width in pixels, like width:>2000, width:<=1080 or width:1000..2000.' },
	{ key: 'height', label: 'Height in pixels', hint: 'A height in pixels, like height:>2000, height:<=1080 or height:1000..2000.' },
	{ key: 'size', label: 'File size', hint: 'A file size, like size:>5mb, size:<=500kb or size:1mb..2mb.' },
	{ key: 'tagcount', label: 'How many tags', hint: 'How many tags, like tagcount:<3, tagcount:>=10 or tagcount:5..10.' },
	{ key: 'folder', label: 'In a folder', hint: 'A folder in the library and the folders in it, like folder:"genshin/hu tao".' },
	{ key: 'file', label: 'File name', hint: 'Part of a file name, or a whole one with * for any letters, like file:hu_tao or file:*.png.' },
	{
		key: 'set',
		label: 'In a set',
		values: [
			{ value: 'any', label: 'In a set' },
			{ value: 'none', label: 'Not in a set' },
		],
	},
	{ key: 'similar', label: 'Similar to an image', hint: "An image's number, for it and the images that look like it, like similar:1234." },
	{ key: 'order', label: 'The order', values: Object.entries(ORDERS).map(([value, sort]) => ({ value, label: SORT_LABELS[sort] })) },
];

const WORDS: readonly TermCompletion[] = [
	{ term: 'inbox', label: 'In the inbox', finished: true },
	{ term: 'archived', label: 'Archived', finished: true },
	{ term: 'suggestions', label: 'With suggestions waiting', finished: true },
	{ term: 'duplicates', label: 'With more than one file', finished: true },
];

function keyed(word: string): KeyedTerm | undefined {
	const colon = word.indexOf(':');
	if (colon <= 0) return undefined;
	const key = word.slice(0, colon).toLowerCase();
	return KEYED.find((term) => term.key === key);
}

export function termCompletions(word: string, features: LibraryFeatures): TermCompletion[] {
	const typed = word.toLowerCase();
	if (typed.indexOf(':') > 0) {
		const term = keyed(typed);
		if (!term?.values || (term.key === 'rating' && !features.ratings)) return [];
		const value = typed.slice(term.key.length + 1);
		const listed = term.commas ? value.slice(0, value.lastIndexOf(',') + 1) : '';
		const last = value.slice(listed.length);
		return term.values
			.filter((choice) => choice.value.startsWith(last))
			.map((choice) => ({ term: `${term.key}:${listed}${choice.value}`, label: choice.label, finished: true }));
	}
	if (typed.length < 2) return [];
	return [
		...KEYED.filter((other) => features.ratings || other.key !== 'rating').map((other) => ({ term: `${other.key}:`, label: other.label, finished: false })),
		...WORDS.filter((other) => features.suggestions || other.term !== 'suggestions'),
	].filter((completion) => completion.term.startsWith(typed) && completion.term !== typed);
}

export function termHint(word: string): string | null {
	return keyed(word)?.hint ?? null;
}

export function isTerm(word: string): boolean {
	const typed = word.toLowerCase();
	return typed.indexOf(':') > 0 ? keyed(typed) !== undefined : WORDS.some((term) => term.term === typed);
}
