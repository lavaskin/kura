import { ACCEPT_HINT, BACK_HINT, keysWith, RATING_HINT } from './keys';

describe('keysWith', () => {
	const hints = [ACCEPT_HINT, RATING_HINT, BACK_HINT];

	it('leaves out the rating and suggestion hints when those settings are off', () => {
		expect(keysWith(hints, { ratings: true, suggestions: true })).toEqual([ACCEPT_HINT, RATING_HINT, BACK_HINT]);
		expect(keysWith(hints, { ratings: false, suggestions: true })).toEqual([ACCEPT_HINT, BACK_HINT]);
		expect(keysWith(hints, { ratings: true, suggestions: false })).toEqual([RATING_HINT, BACK_HINT]);
		expect(keysWith(hints, { ratings: false, suggestions: false })).toEqual([BACK_HINT]);
	});
});
