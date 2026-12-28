import { ACCEPT_HINTS, BACK_HINT, IMAGE_KEYS, ImageAction, keyAction, KeyHint, PressedKey, RATING_HINT, UNDO_HINT, ZOOM_HINT } from '@app/shared/keys';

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
	...ACCEPT_HINTS,
	RATING_HINT,
	UNDO_HINT,
	{ keys: 'A', does: 'Archive or move to inbox' },
	{ keys: 'I', does: 'Show or hide this panel' },
	{ keys: 'Delete', does: 'Delete' },
];

export const VIEW_ONLY_KEYS: readonly KeyHint[] = [
	{ keys: '← →', does: 'Previous and next' },
	SET_HINT,
	BACK_HINT,
	ZOOM_HINT,
	{ keys: 'I', does: 'Show or hide this panel' },
];

const CHANGES = new Set<ViewerAction['kind']>(['tag', 'accept', 'rate', 'undo', 'archive', 'delete']);

export function changesImage(action: ViewerAction): boolean {
	return CHANGES.has(action.kind);
}

const SHOWS_CONTROLS = new Set<ViewerAction['kind']>([...CHANGES, 'info']);

export function showsControls(action: ViewerAction): boolean {
	return SHOWS_CONTROLS.has(action.kind);
}

export function viewerAction(event: PressedKey): ViewerAction | null {
	return keyAction(event, KEYS);
}
