import { KeyHint, PressedKey, UNDO_HINT } from '@app/shared/keys';

export type GridAction = { kind: 'undo' | 'select' | 'clear' | 'delete' };

const KEYS: Readonly<Record<string, GridAction>> = {
	Escape: { kind: 'clear' },
	Delete: { kind: 'delete' },
};

export const GRID_KEYS: readonly KeyHint[] = [
	{ keys: 'Ctrl+A', does: 'Select every image loaded' },
	{ keys: 'Esc', does: 'Clear the selection' },
	{ keys: 'Delete', does: 'Delete them' },
	UNDO_HINT,
];

export function gridAction(event: PressedKey): GridAction | null {
	const ctrl = event.ctrlKey || event.metaKey;
	if (ctrl && !event.altKey && !event.shiftKey) {
		const key = event.key.toLowerCase();
		return key === 'z' ? { kind: 'undo' } : key === 'a' ? { kind: 'select' } : null;
	}
	if (ctrl || event.altKey) return null;
	return KEYS[event.key] ?? null;
}
