import { ACCEPT_HINTS, BACK_HINT, IMAGE_KEYS, keyAction, keysWith, PressedKey, RATING_HINT } from './keys';

describe('keysWith', () => {
	const hints = [...ACCEPT_HINTS, RATING_HINT, BACK_HINT];

	it('leaves out the rating and suggestion hints when those settings are off', () => {
		expect(keysWith(hints, { ratings: true, suggestions: true })).toEqual([...ACCEPT_HINTS, RATING_HINT, BACK_HINT]);
		expect(keysWith(hints, { ratings: false, suggestions: true })).toEqual([...ACCEPT_HINTS, BACK_HINT]);
		expect(keysWith(hints, { ratings: true, suggestions: false })).toEqual([RATING_HINT, BACK_HINT]);
		expect(keysWith(hints, { ratings: false, suggestions: false })).toEqual([BACK_HINT]);
	});
});

describe('keyAction', () => {
	function pressed(key: string, held: Partial<PressedKey> = {}) {
		return keyAction({ key, code: 'KeyY', shiftKey: false, ctrlKey: false, metaKey: false, altKey: false, ...held }, IMAGE_KEYS);
	}

	it('adds every suggestion only with Shift held on Y, whatever Caps Lock does to the letter', () => {
		expect(pressed('y')).toEqual({ kind: 'accept', all: false });
		expect(pressed('Y')).toEqual({ kind: 'accept', all: false });
		expect(pressed('Y', { shiftKey: true })).toEqual({ kind: 'accept', all: true });
		expect(pressed('y', { shiftKey: true })).toEqual({ kind: 'accept', all: true });
	});

	it('leaves Y with Ctrl, Cmd or Alt to the browser', () => {
		for (const held of [{ ctrlKey: true }, { metaKey: true }, { altKey: true }]) {
			expect(pressed('y', held)).toBeNull();
			expect(pressed('Y', { ...held, shiftKey: true })).toBeNull();
		}
	});
});
