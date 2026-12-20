import { PressedKey } from '@app/shared/keys';
import { bucketsAction } from './buckets-keys';

function key(key: string, code = '', held: Partial<Pick<PressedKey, 'shiftKey' | 'ctrlKey' | 'metaKey' | 'altKey'>> = {}): PressedKey {
	return { key, code, shiftKey: false, ctrlKey: false, metaKey: false, altKey: false, ...held };
}

describe('bucketsAction', () => {
	it('reads a number key by the key it was pressed on, so Shift keeps the image in that bucket rather than rating it, whatever the key types', () => {
		expect(bucketsAction(key('4', 'Digit4'))).toEqual({ kind: 'bucket', key: 4, stay: false });
		expect(bucketsAction(key('$', 'Digit4', { shiftKey: true }))).toEqual({ kind: 'bucket', key: 4, stay: true });
		expect(bucketsAction(key('4', '', { shiftKey: true }))).toEqual({ kind: 'bucket', key: 4, stay: true });
		expect(bucketsAction(key('(', 'Digit9', { shiftKey: true }))).toEqual({ kind: 'bucket', key: 9, stay: true });
		expect(bucketsAction(key('1', 'Numpad1'))).toEqual({ kind: 'bucket', key: 1, stay: false });
	});

	it('leaves the number keys that mean nothing in buckets to the browser', () => {
		expect(bucketsAction(key('0', 'Digit0'))).toBeNull();
		expect(bucketsAction(key(')', 'Digit0', { shiftKey: true }))).toBeNull();
		expect(bucketsAction(key('1', 'Digit1', { altKey: true }))).toBeNull();
		expect(bucketsAction(key('1', 'Digit1', { ctrlKey: true }))).toBeNull();
	});
});
