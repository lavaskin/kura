import { PressedKey } from '@app/shared/keys';
import { bucketsAction } from './buckets-keys';

function key(key: string, code = '', held: Partial<Pick<PressedKey, 'shiftKey' | 'ctrlKey' | 'metaKey' | 'altKey'>> = {}): PressedKey {
	return { key, code, shiftKey: false, ctrlKey: false, metaKey: false, altKey: false, ...held };
}

describe('bucketsAction', () => {
	it('reads a number key by the key it was pressed on, so Shift with one keeps the image in that bucket whatever the key types', () => {
		expect(bucketsAction(key('4', 'Digit4'), 9)).toEqual({ kind: 'bucket', key: 4, stay: false });
		expect(bucketsAction(key('$', 'Digit4', { shiftKey: true }), 9)).toEqual({ kind: 'bucket', key: 4, stay: true });
		expect(bucketsAction(key('4', '', { shiftKey: true }), 9)).toEqual({ kind: 'bucket', key: 4, stay: true });
		expect(bucketsAction(key('(', 'Digit9', { shiftKey: true }), 9)).toEqual({ kind: 'bucket', key: 9, stay: true });
		expect(bucketsAction(key('1', 'Numpad1'), 9)).toEqual({ kind: 'bucket', key: 1, stay: false });
	});

	it('leaves the number keys that mean nothing in buckets to the browser', () => {
		expect(bucketsAction(key('0', 'Digit0'), 9)).toBeNull();
		expect(bucketsAction(key(')', 'Digit0', { shiftKey: true }), 9)).toBeNull();
		expect(bucketsAction(key('1', 'Digit1', { altKey: true }), 9)).toBeNull();
		expect(bucketsAction(key('1', 'Digit1', { ctrlKey: true }), 9)).toBeNull();
	});

	it('takes a number key with no bucket on it as what it types, so / still adds a tag where the layout puts it on Shift+7 while there are fewer than seven buckets', () => {
		expect(bucketsAction(key('/', 'Digit7', { shiftKey: true }), 3)).toEqual({ kind: 'tag' });
		expect(bucketsAction(key('/', 'Digit7', { shiftKey: true }), 7)).toEqual({ kind: 'bucket', key: 7, stay: true });
		expect(bucketsAction(key('4', 'Digit4'), 3)).toBeNull();
		expect(bucketsAction(key('$', 'Digit4', { shiftKey: true }), 3)).toBeNull();
	});
});
