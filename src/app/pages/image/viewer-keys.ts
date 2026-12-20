import { BACK_HINT, IMAGE_KEYS, ImageAction, keyAction, KeyHint, PressedKey, RATING_HINT, ZOOM_HINT } from '@app/shared/keys';

export type ViewerAction = ImageAction | { kind: 'archive' | 'info' };

const KEYS: Readonly<Record<string, ViewerAction>> = {
	...IMAGE_KEYS,
	a: { kind: 'archive' },
	i: { kind: 'info' },
};

export const VIEWER_KEYS: readonly KeyHint[] = [
	{ keys: '← →', does: 'Previous and next' },
	BACK_HINT,
	ZOOM_HINT,
	{ keys: 'T', does: 'Add a tag' },
	RATING_HINT,
	{ keys: 'Ctrl+Z', does: 'Undo the last change' },
	{ keys: 'A', does: 'Archive or move to inbox' },
	{ keys: 'I', does: 'Show or hide this panel' },
	{ keys: 'Delete', does: 'Delete' },
];

export function viewerAction(event: PressedKey): ViewerAction | null {
	return keyAction(event, KEYS);
}
