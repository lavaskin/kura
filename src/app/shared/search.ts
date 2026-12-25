import type { ImageSort } from '@app/shared/browse-query';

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
		if (term.startsWith(ORDER)) {
			const order = term.slice(ORDER.length).trim();
			return Object.hasOwn(ORDERS, order) ? ORDERS[order] : null;
		}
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

export function quoted(text: string): string {
	return `"${text.replaceAll('\\', '\\\\').replaceAll('"', '\\"')}"`;
}

export function searchTermFor(name: string): string {
	return name.includes('"') ? quoted(name) : name;
}
