import { ACCEPT_HINT, BACK_HINT, keysWith, RATING_HINT } from './keys';

describe('keysWith', () => {
	const hints = [ACCEPT_HINT, RATING_HINT, BACK_HINT];

	it('leaves out the rating and suggestion hints when those settings are off', () => {
		expect(keysWith(hints, true, true)).toEqual([ACCEPT_HINT, RATING_HINT, BACK_HINT]);
		expect(keysWith(hints, false, true)).toEqual([ACCEPT_HINT, BACK_HINT]);
		expect(keysWith(hints, true, false)).toEqual([RATING_HINT, BACK_HINT]);
		expect(keysWith(hints, false, false)).toEqual([BACK_HINT]);
	});
});
