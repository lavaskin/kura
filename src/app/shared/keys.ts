import { Rating } from '@app/models/library-image';

export interface KeyHint {
	keys: string;
	does: string;
}

export type PressedKey = Pick<KeyboardEvent, 'key' | 'code' | 'shiftKey' | 'ctrlKey' | 'metaKey' | 'altKey'>;

export type Zoom = 'in' | 'out' | 'fit';

export type ImageAction =
	| { kind: 'previous' | 'next' | 'close' | 'tag' | 'delete' | 'undo' }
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
	Delete: { kind: 'delete' },
};

const RATINGS_BY_NUMBER: Readonly<Record<string, Rating>> = {
	'0': 'unrated',
	'1': 'general',
	'2': 'sensitive',
	'3': 'questionable',
	'4': 'explicit',
};

export const RATING_HINT: KeyHint = { keys: 'Shift+1–4', does: 'Rate general to explicit' };

export const ZOOM_HINT: KeyHint = { keys: '+ − F', does: 'Zoom in, out and fit' };

export const BACK_HINT: KeyHint = { keys: 'Esc', does: 'Back to the grid' };

export function numberKey(event: Pick<KeyboardEvent, 'key' | 'code'>): string | null {
	return /^Digit(\d)$/.exec(event.code)?.[1] ?? (/^\d$/.test(event.key) ? event.key : null);
}

export function ratingKey(event: Pick<PressedKey, 'key' | 'code' | 'shiftKey'>): Rating | null {
	const number = event.shiftKey ? numberKey(event) : null;
	return number !== null && number in RATINGS_BY_NUMBER ? RATINGS_BY_NUMBER[number] : null;
}

export function keysWith(hints: readonly KeyHint[], ratings: boolean): readonly KeyHint[] {
	return ratings ? hints : hints.filter((hint) => hint !== RATING_HINT);
}

export function keyAction<A extends { kind: string }>(event: PressedKey, keys: Readonly<Record<string, A>>): A | ImageAction | null {
	if (event.ctrlKey || event.metaKey) {
		return !event.altKey && !event.shiftKey && event.key.toLowerCase() === 'z' ? { kind: 'undo' } : null;
	}
	if (event.altKey) return null;
	const rating = ratingKey(event);
	if (rating) return { kind: 'rate', rating };
	return keys[event.key.length === 1 ? event.key.toLowerCase() : event.key] ?? null;
}
