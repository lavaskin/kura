import { PressedKey } from '@app/shared/keys';
import { triageAction } from './triage-keys';

function key(key: string, code = '', held: Partial<Pick<PressedKey, 'shiftKey' | 'ctrlKey' | 'metaKey' | 'altKey'>> = {}): PressedKey {
	return { key, code, shiftKey: false, ctrlKey: false, metaKey: false, altKey: false, ...held };
}

describe('triageAction', () => {
	it('reads a number key by the key it was pressed on, so Shift rates rather than toggling a preset whatever the key types', () => {
		expect(triageAction(key('4', 'Digit4'))).toEqual({ kind: 'preset', key: 4 });
		expect(triageAction(key('$', 'Digit4', { shiftKey: true }))).toEqual({ kind: 'rate', rating: 'explicit' });
		expect(triageAction(key('4', '', { shiftKey: true }))).toEqual({ kind: 'rate', rating: 'explicit' });
		expect(triageAction(key(')', 'Digit0', { shiftKey: true }))).toEqual({ kind: 'rate', rating: 'unrated' });
		expect(triageAction(key('&', 'Digit1'))).toEqual({ kind: 'preset', key: 1 });
		expect(triageAction(key('1', 'Numpad1'))).toEqual({ kind: 'preset', key: 1 });
	});

	it('leaves the number keys that mean nothing in triage to the browser', () => {
		expect(triageAction(key('0', 'Digit0'))).toBeNull();
		expect(triageAction(key('%', 'Digit5', { shiftKey: true }))).toBeNull();
		expect(triageAction(key('1', 'Digit1', { altKey: true }))).toBeNull();
		expect(triageAction(key('1', 'Digit1', { ctrlKey: true }))).toBeNull();
	});

	it('takes a number key that means nothing with Shift as what it types, so / on Shift+7 still adds a tag', () => {
		expect(triageAction(key('/', 'Digit7', { shiftKey: true }))).toEqual({ kind: 'tag' });
		expect(triageAction(key('+', 'Equal', { shiftKey: true }))).toEqual({ kind: 'zoom', zoom: 'in' });
		expect(triageAction(key('T', 'KeyT', { shiftKey: true }))).toEqual({ kind: 'tag' });
	});

	it('undoes on Ctrl+Z or Cmd+Z alone', () => {
		expect(triageAction(key('z', 'KeyZ', { ctrlKey: true }))).toEqual({ kind: 'undo' });
		expect(triageAction(key('z', 'KeyZ', { metaKey: true }))).toEqual({ kind: 'undo' });
		expect(triageAction(key('Z', 'KeyZ', { ctrlKey: true, shiftKey: true }))).toBeNull();
		expect(triageAction(key('z', 'KeyZ'))).toBeNull();
	});
});
