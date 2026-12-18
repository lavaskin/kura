import { convertToParamMap } from '@angular/router';
import { browseQueryFrom, browseQueryParams, DEFAULT_QUERY } from './browse-query';

describe('browseQueryFrom', () => {
	it('reads back what it wrote into the address', () => {
		const query = { sort: 'random', seed: 1234, media: ['animation', 'video'], show: 'inbox' } as const;

		const params = Object.entries(browseQueryParams({ ...query, media: [...query.media] })).filter(([, value]) => value !== null);

		expect(browseQueryFrom(convertToParamMap(Object.fromEntries(params)))).toEqual(query);
	});

	it("falls back to the defaults for anything in the address it doesn't know", () => {
		const params = convertToParamMap({ sort: 'sideways', seed: '12', media: 'audio,', show: 'trash' });

		expect(browseQueryFrom(params)).toEqual(DEFAULT_QUERY);
	});

	it("starts a random order again from 0 when its seed is too big for the API's 32-bit seed", () => {
		const params = convertToParamMap({ sort: 'random', seed: String(2 ** 31) });

		expect(browseQueryFrom(params)).toEqual({ ...DEFAULT_QUERY, sort: 'random', seed: 0 });
	});
});
