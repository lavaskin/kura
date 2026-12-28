import { LibraryFeatures } from '@app/models/library';
import { Rating } from '@app/models/library-image';

export interface KeyHint {
	keys: string;
	does: string;
}

export type PressedKey = Pick<KeyboardEvent, 'key' | 'code' | 'shiftKey' | 'ctrlKey' | 'metaKey' | 'altKey'>;

export type Zoom = 'in' | 'out' | 'fit';

export type ImageAction =
	| { kind: 'previous' | 'next' | 'close' | 'tag' | 'delete' | 'undo' }
	| { kind: 'accept'; all: boolean }
	| { kind: 'zoom'; zoom: Zoom }
	| { kind: 'rate'; rating: Rating };

export const IMAGE_KEYS: Readonly<Record<string, ImageAction>> = {
	ArrowLeft: { kind: 'previous' },
	ArrowRight: { kind: 'next' },
	Escape: { kind: 'close' },
	'+': { kind: 'zoom', zoom: 'in' },
	'=': { kind: 'zoom', zoom: 'in' },
	'-': { kind: 'zoom', zoom: 'out' },
	f: { kind: 'zoom', zoom: 'fit' },
	t: { kind: 'tag' },
	y: { kind: 'accept', all: false },
	Delete: { kind: 'delete' },
	g: { kind: 'rate', rating: 'general' },
	s: { kind: 'rate', rating: 'sensitive' },
	q: { kind: 'rate', rating: 'questionable' },
	e: { kind: 'rate', rating: 'explicit' },
};

export const RATING_HINT: KeyHint = { keys: 'G S Q E', does: 'Rate general to explicit' };

export const ACCEPT_HINTS: readonly KeyHint[] = [
	{ keys: 'Y', does: 'Add existing suggested tags' },
	{ keys: 'Shift+Y', does: 'Add every suggestion' },
];

export const ZOOM_HINT: KeyHint = { keys: '+ − F', does: 'Zoom in, out and fit' };

export const BACK_HINT: KeyHint = { keys: 'Esc', does: 'Back to the grid' };

export const UNDO_HINT: KeyHint = { keys: 'Ctrl+Z', does: 'Undo the last change' };

export const NUMBER_KEYS: readonly number[] = [1, 2, 3, 4, 5, 6, 7, 8, 9];

const HELD_DOWN: ReadonlySet<string> = new Set(['previous', 'next', 'setPrevious', 'setNext', 'zoom']);

export function repeatDropped(event: Pick<KeyboardEvent, 'repeat'>, action: { kind: string }): boolean {
	return event.repeat && !HELD_DOWN.has(action.kind);
}

function numberKey(event: Pick<KeyboardEvent, 'key' | 'code'>): string | null {
	return /^Digit(\d)$/.exec(event.code)?.[1] ?? (/^\d$/.test(event.key) ? event.key : null);
}

export function pressedNumber(event: PressedKey): number | null {
	if (event.ctrlKey || event.metaKey || event.altKey) return null;
	const number = numberKey(event);
	const key = number === null ? null : Number(number);
	return key !== null && NUMBER_KEYS.includes(key) ? key : null;
}

export function keysWith(hints: readonly KeyHint[], features: LibraryFeatures): readonly KeyHint[] {
	return hints.filter((hint) => (features.ratings || hint !== RATING_HINT) && (features.suggestions || !ACCEPT_HINTS.includes(hint)));
}

export function keyOff(action: { kind: string }, features: LibraryFeatures): boolean {
	return (action.kind === 'rate' && !features.ratings) || (action.kind === 'accept' && !features.suggestions);
}

export function keyAction<A extends { kind: string }>(event: PressedKey, keys: Readonly<Record<string, A>>): A | ImageAction | null {
	if (event.ctrlKey || event.metaKey) {
		return !event.altKey && !event.shiftKey && event.key.toLowerCase() === 'z' ? { kind: 'undo' } : null;
	}
	if (event.altKey) return null;
	const action = keys[event.key.length === 1 ? event.key.toLowerCase() : event.key] ?? null;
	return action?.kind === 'accept' ? { kind: 'accept', all: event.shiftKey } : action;
}
