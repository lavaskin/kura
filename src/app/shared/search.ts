import { ImageSort } from '@app/shared/browse-query';

export interface SearchToken {
	start: number;
	end: number;
	text: string;
	unquoted: string;
}

export interface SearchWord {
	start: number;
	end: number;
	operator: '' | '-' | '~';
	word: string;
}

export interface TermCompletion {
	term: string;
	label: string;
	finished: boolean;
}

export const ORDERS: Readonly<Record<string, ImageSort>> = {
	added: 'newest',
	added_asc: 'oldest',
	modified: 'modified',
	size: 'size',
	resolution: 'resolution',
	random: 'random',
	tagcount: 'tagcount',
};

const ORDER = 'order:';

function known<T>(values: Readonly<Record<string, T>>, key: string): T | null {
	return Object.hasOwn(values, key) ? values[key] : null;
}

const TERMS: readonly TermCompletion[] = [
	{ term: 'rating:', label: 'Rated', finished: false },
	{ term: 'type:', label: 'Pictures, animations or videos', finished: false },
	{ term: 'width:', label: 'Width in pixels', finished: false },
	{ term: 'height:', label: 'Height in pixels', finished: false },
	{ term: 'size:', label: 'File size', finished: false },
	{ term: 'tagcount:', label: 'How many tags', finished: false },
	{ term: 'folder:', label: 'In a folder', finished: false },
	{ term: ORDER, label: 'The order', finished: false },
	{ term: 'inbox', label: 'In the inbox', finished: true },
	{ term: 'archived', label: 'Archived', finished: true },
];

const VALUES: Readonly<Record<string, readonly { value: string; label: string }[]>> = {
	rating: [
		{ value: 'general', label: 'General' },
		{ value: 'sensitive', label: 'Sensitive' },
		{ value: 'questionable', label: 'Questionable' },
		{ value: 'explicit', label: 'Explicit' },
		{ value: 'none', label: 'Unrated' },
	],
	type: [
		{ value: 'image', label: 'Pictures' },
		{ value: 'animation', label: 'Animations' },
		{ value: 'video', label: 'Videos' },
	],
	order: [
		{ value: 'added', label: 'Newest added' },
		{ value: 'added_asc', label: 'Oldest added' },
		{ value: 'modified', label: 'Recently modified' },
		{ value: 'size', label: 'Largest files' },
		{ value: 'resolution', label: 'Highest resolution' },
		{ value: 'random', label: 'Random' },
		{ value: 'tagcount', label: 'Most tags' },
	],
};

const HINTS: Readonly<Record<string, string>> = {
	width: 'A width in pixels, like width:>2000, width:<=1080 or width:1000..2000.',
	height: 'A height in pixels, like height:>2000, height:<=1080 or height:1000..2000.',
	size: 'A file size, like size:>5mb, size:<=500kb or size:1mb..2mb.',
	tagcount: 'How many tags, like tagcount:<3, tagcount:>=10 or tagcount:5..10.',
	folder: 'A folder in the library and the folders in it, like folder:"genshin/hu tao".',
};

export function searchTokens(text: string): SearchToken[] {
	const tokens: SearchToken[] = [];
	let i = 0;
	while (i < text.length) {
		if (/\s/.test(text[i])) {
			i++;
			continue;
		}
		const start = i;
		let quoted = false;
		let unquoted = '';
		while (i < text.length && (quoted || !/\s/.test(text[i]))) {
			if (text[i] === '"') quoted = !quoted;
			else if (quoted && text[i] === '\\' && (text[i + 1] === '"' || text[i + 1] === '\\')) unquoted += text[++i];
			else unquoted += text[i];
			i++;
		}
		tokens.push({ start, end: i, text: text.slice(start, i), unquoted });
	}
	return tokens;
}

export function searchOrder(text: string): ImageSort | null {
	for (const token of searchTokens(text)) {
		const term = token.unquoted.toLowerCase();
		if (term.startsWith(ORDER)) return known(ORDERS, term.slice(ORDER.length).trim());
	}
	return null;
}

export function withoutOrder(text: string): string {
	return searchTokens(text)
		.filter((token) => !token.unquoted.toLowerCase().startsWith(ORDER))
		.map((token) => token.text)
		.join(' ');
}

export function wordAt(text: string, caret: number): SearchWord {
	const token = searchTokens(text).find((candidate) => candidate.start < caret && caret <= candidate.end);
	if (!token) return { start: caret, end: caret, operator: '', word: '' };
	const operator = token.text[0] === '-' || token.text[0] === '~' ? token.text[0] : '';
	return { start: token.start, end: token.end, operator, word: token.text.slice(operator.length) };
}

export function replaceWord(text: string, word: SearchWord, replacement: string, finished: boolean): { text: string; caret: number } {
	const before = text.slice(0, word.start);
	const after = text.slice(word.end);
	const spaced = finished && /^\s/.test(after);
	const inserted = word.operator + replacement + (finished && !spaced ? ' ' : '');
	return { text: before + inserted + after, caret: before.length + inserted.length + (spaced ? 1 : 0) };
}

export function termCompletions(word: string, ratings: boolean): TermCompletion[] {
	const typed = word.toLowerCase();
	const colon = typed.indexOf(':');
	if (colon > 0) {
		const key = typed.slice(0, colon);
		if (key === 'rating' && !ratings) return [];
		const value = typed.slice(colon + 1);
		const listed = key === 'order' ? '' : value.slice(0, value.lastIndexOf(',') + 1);
		const last = value.slice(listed.length);
		return (known(VALUES, key) ?? [])
			.filter((choice) => choice.value.startsWith(last))
			.map((choice) => ({ term: `${key}:${listed}${choice.value}`, label: choice.label, finished: true }));
	}
	if (typed.length < 2) return [];
	return TERMS.filter((term) => term.term.startsWith(typed) && term.term !== typed && (ratings || term.term !== 'rating:'));
}

export function termHint(word: string): string | null {
	const colon = word.indexOf(':');
	return colon > 0 ? known(HINTS, word.slice(0, colon).toLowerCase()) : null;
}

export function isTerm(word: string): boolean {
	const typed = word.toLowerCase();
	const colon = typed.indexOf(':');
	const key = typed.slice(0, colon);
	return colon > 0 ? Object.hasOwn(VALUES, key) || Object.hasOwn(HINTS, key) : TERMS.some((term) => term.finished && term.term === typed);
}

export function searchTermFor(name: string): string {
	return name.includes('"') ? `"${name.replaceAll('\\', '\\\\').replaceAll('"', '\\"')}"` : name;
}
