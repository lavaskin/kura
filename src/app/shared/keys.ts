import { Rating } from '@app/models/library-image';

export interface KeyHint {
	keys: string;
	does: string;
}

export type PressedKey = Pick<KeyboardEvent, 'key' | 'code' | 'shiftKey'>;

const RATINGS_BY_NUMBER: Readonly<Record<string, Rating>> = {
	'0': 'unrated',
	'1': 'general',
	'2': 'sensitive',
	'3': 'questionable',
	'4': 'explicit',
};

export const RATING_HINT: KeyHint = { keys: 'Shift+1–4 0', does: 'Rate general to explicit, or unrated: the same again clears it' };

export function numberKey(event: Pick<KeyboardEvent, 'key' | 'code'>): string | null {
	return /^Digit(\d)$/.exec(event.code)?.[1] ?? (/^\d$/.test(event.key) ? event.key : null);
}

export function ratingKey(event: PressedKey): Rating | null {
	const number = event.shiftKey ? numberKey(event) : null;
	return number !== null && number in RATINGS_BY_NUMBER ? RATINGS_BY_NUMBER[number] : null;
}

export function keysWith(hints: readonly KeyHint[], ratings: boolean): readonly KeyHint[] {
	return ratings ? hints : hints.filter((hint) => hint !== RATING_HINT);
}
