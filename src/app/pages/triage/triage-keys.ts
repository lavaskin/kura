import { ACCEPT_HINTS, BACK_HINT, IMAGE_KEYS, ImageAction, keyAction, KeyHint, PressedKey, pressedNumber, RATING_HINT, ZOOM_HINT } from '@app/shared/keys';

export type TriageAction = ImageAction | { kind: 'archive' | 'copy' } | { kind: 'preset'; key: number };

const KEYS: Readonly<Record<string, TriageAction>> = {
	...IMAGE_KEYS,
	Enter: { kind: 'archive' },
	'/': { kind: 'tag' },
	c: { kind: 'copy' },
};

export const TRIAGE_KEYS: readonly KeyHint[] = [
	{ keys: 'Enter', does: 'Archive and go to the next' },
	{ keys: '← →', does: 'Previous and next, without archiving' },
	{ keys: 'Delete', does: 'Delete and go to the next' },
	{ keys: 'T /', does: 'Add a tag' },
	...ACCEPT_HINTS,
	{ keys: '1–9', does: "Put a preset's tag on or take it off" },
	RATING_HINT,
	{ keys: 'C', does: "Copy the previous image's tags and rating" },
	{ keys: 'Ctrl+Z', does: 'Undo, going back to its image' },
	ZOOM_HINT,
	BACK_HINT,
];

export function triageAction(event: PressedKey): TriageAction | null {
	const key = event.shiftKey ? null : pressedNumber(event);
	if (key !== null) return { kind: 'preset', key };
	return keyAction(event, KEYS);
}
