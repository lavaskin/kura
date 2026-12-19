import { Rating } from '@app/models/library-image';
import { KeyHint, numberKey, RATING_HINT, ratingKey } from '@app/shared/keys';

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

export function triageAction(event: TriageKey): TriageAction | null {
	if (event.ctrlKey || event.metaKey) {
		return !event.altKey && !event.shiftKey && event.key.toLowerCase() === 'z' ? { kind: 'undo' } : null;
	}
	if (event.altKey) return null;
	const rating = ratingKey(event);
	if (rating) return { kind: 'rate', rating };
	const number = numberKey(event);
	if (number !== null && !event.shiftKey && number !== '0') return { kind: 'preset', key: Number(number) };
	return KEYS[event.key.length === 1 ? event.key.toLowerCase() : event.key] ?? null;
}
