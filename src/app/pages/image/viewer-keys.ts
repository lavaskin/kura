import { BACK_HINT, IMAGE_KEYS, ImageAction, keyAction, KeyHint, PressedKey, RATING_HINT, UNDO_HINT, ZOOM_HINT } from '@app/shared/keys';

export type ViewerAction = ImageAction | { kind: 'archive' | 'info' | 'setPrevious' | 'setNext' };

const KEYS: Readonly<Record<string, ViewerAction>> = {
	...IMAGE_KEYS,
	ArrowUp: { kind: 'setPrevious' },
	ArrowDown: { kind: 'setNext' },
	a: { kind: 'archive' },
	i: { kind: 'info' },
};

export const SET_HINT: KeyHint = { keys: '↑ ↓', does: 'Previous and next in set' };

export const VIEWER_KEYS: readonly KeyHint[] = [
	{ keys: '← →', does: 'Previous and next' },
	SET_HINT,
	BACK_HINT,
	ZOOM_HINT,
	{ keys: 'T', does: 'Add a tag' },
	RATING_HINT,
	UNDO_HINT,
	{ keys: 'A', does: 'Archive or move to inbox' },
	{ keys: 'I', does: 'Show or hide this panel' },
	{ keys: 'Delete', does: 'Delete' },
];

export function viewerAction(event: PressedKey): ViewerAction | null {
	return keyAction(event, KEYS);
}
