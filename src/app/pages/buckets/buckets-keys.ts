import { BACK_HINT, IMAGE_KEYS, ImageAction, keyAction, KeyHint, numberKey, PressedKey, RATING_HINT, ZOOM_HINT } from '@app/shared/keys';

export type BucketsAction = ImageAction | { kind: 'bucket'; key: number; stay: boolean };

export const BUCKET_KEYS: readonly number[] = [1, 2, 3, 4, 5, 6, 7, 8, 9];

const KEYS: Readonly<Record<string, BucketsAction>> = {
	...IMAGE_KEYS,
	' ': { kind: 'next' },
	'/': { kind: 'tag' },
};

export function bucketsKeys(archiving: boolean): readonly KeyHint[] {
	return [
		{ keys: '1–9', does: archiving ? 'Put in that bucket, archive and go to the next' : 'Put in that bucket and go to the next' },
		{ keys: 'Shift+1–9', does: 'Put in that bucket too, and stay' },
		{ keys: 'Space →', does: 'Skip, leaving it as it is' },
		{ keys: '←', does: 'Back to the previous image' },
		{ keys: 'Delete', does: 'Delete and go to the next' },
		{ keys: 'T /', does: 'Add a tag' },
		RATING_HINT,
		{ keys: 'Ctrl+Z', does: 'Undo, going back to its image' },
		ZOOM_HINT,
		BACK_HINT,
	];
}

export function bucketsAction(event: PressedKey): BucketsAction | null {
	const held = event.ctrlKey || event.metaKey || event.altKey;
	const number = held ? null : numberKey(event);
	const key = number === null ? null : Number(number);
	if (key !== null && BUCKET_KEYS.includes(key)) return { kind: 'bucket', key, stay: event.shiftKey };
	return keyAction(event, KEYS);
}
