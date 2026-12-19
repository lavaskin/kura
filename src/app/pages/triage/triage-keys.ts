import { KeyHint } from '@app/components/key-list/key-list';
import { Rating } from '@app/models/library-image';
import { RATING_KEYS } from '@app/shared/tags';

export type TriageAction =
	| { kind: 'archive' | 'next' | 'previous' | 'delete' | 'tag' | 'copy' | 'undo' | 'zoomIn' | 'zoomOut' | 'fit' | 'close' }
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
	'+': { kind: 'zoomIn' },
	'=': { kind: 'zoomIn' },
	'-': { kind: 'zoomOut' },
	f: { kind: 'fit' },
	Escape: { kind: 'close' },
};

export const RATING_HINT: KeyHint = { keys: 'Shift+1–4 0', does: 'Rate general to explicit, or unrated: the same again clears it' };

export const TRIAGE_KEYS: readonly KeyHint[] = [
	{ keys: 'Enter', does: 'Archive and go to the next' },
	{ keys: '← →', does: 'Previous and next, without archiving' },
	{ keys: 'Delete', does: 'Delete and go to the next' },
	{ keys: 'T /', does: 'Add a tag' },
	{ keys: '1–9', does: "Put a preset's tag on or take it off" },
	RATING_HINT,
	{ keys: 'C', does: "Copy the previous image's tags and rating" },
	{ keys: 'Ctrl+Z', does: 'Undo, going back to its image' },
	{ keys: '+ − F', does: 'Zoom in, out and fit' },
	{ keys: 'Esc', does: 'Back to the grid' },
];

function digitOf(event: TriageKey): string | null {
	return /^Digit(\d)$/.exec(event.code)?.[1] ?? (/^\d$/.test(event.key) ? event.key : null);
}

export function triageAction(event: TriageKey): TriageAction | null {
	if (event.ctrlKey || event.metaKey) {
		return !event.altKey && !event.shiftKey && event.key.toLowerCase() === 'z' ? { kind: 'undo' } : null;
	}
	if (event.altKey) return null;
	const digit = digitOf(event);
	if (digit !== null && event.shiftKey && digit in RATING_KEYS) return { kind: 'rate', rating: RATING_KEYS[digit] };
	if (digit !== null && !event.shiftKey && digit !== '0') return { kind: 'preset', key: Number(digit) };
	return KEYS[event.key.length === 1 ? event.key.toLowerCase() : event.key] ?? null;
}
