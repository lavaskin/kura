import { Rating } from '@app/models/library-image';
import { RATING_KEYS } from '@app/shared/tags';

export type TriageAction =
	| { kind: 'archive' | 'next' | 'previous' | 'delete' | 'tag' | 'copy' | 'undo' | 'keys' | 'close' }
	| { kind: 'preset'; key: number }
	| { kind: 'rate'; rating: Rating };

export type TriageKey = Pick<KeyboardEvent, 'key' | 'code' | 'shiftKey' | 'ctrlKey' | 'metaKey' | 'altKey'>;

const KEYS: Readonly<Record<string, TriageAction>> = {
	Enter: { kind: 'archive' },
	ArrowRight: { kind: 'next' },
	ArrowLeft: { kind: 'previous' },
	Delete: { kind: 'delete' },
	'/': { kind: 'tag' },
	t: { kind: 'tag' },
	c: { kind: 'copy' },
	'?': { kind: 'keys' },
	Escape: { kind: 'close' },
};

function digitOf(event: TriageKey): string | null {
	return /^Digit(\d)$/.exec(event.code)?.[1] ?? (/^\d$/.test(event.key) ? event.key : null);
}

export function triageAction(event: TriageKey): TriageAction | null {
	if (event.ctrlKey || event.metaKey) {
		return !event.altKey && !event.shiftKey && event.key.toLowerCase() === 'z' ? { kind: 'undo' } : null;
	}
	if (event.altKey) return null;
	const named = KEYS[event.key.length === 1 ? event.key.toLowerCase() : event.key];
	if (named) return named;
	const digit = digitOf(event);
	if (digit === null) return null;
	if (event.shiftKey) return digit in RATING_KEYS ? { kind: 'rate', rating: RATING_KEYS[digit] } : null;
	return digit === '0' ? null : { kind: 'preset', key: Number(digit) };
}
