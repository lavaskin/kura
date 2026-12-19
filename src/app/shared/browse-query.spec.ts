import { convertToParamMap } from '@angular/router';
import { BrowseQuery, browseQueryFrom, browseQueryParams, DEFAULT_QUERY, withSearch } from './browse-query';

describe('browseQueryFrom', () => {
	it('reads back what it wrote into the address', () => {
		const query = { sort: 'random', seed: 1234, media: ['animation', 'video'], show: 'inbox', search: 'hu_tao -swimsuit', safe: false } as const;

		const params = Object.entries(browseQueryParams({ ...query, media: [...query.media] })).filter(([, value]) => value !== null);

		expect(browseQueryFrom(convertToParamMap(Object.fromEntries(params)), false)).toEqual(query);
	});

	it("falls back to the defaults for anything in the address it doesn't know", () => {
		const params = convertToParamMap({ sort: 'sideways', seed: '12', media: 'audio,', show: 'trash' });

		expect(browseQueryFrom(params, false)).toEqual(DEFAULT_QUERY);
	});

	it('keeps the seed when the search, rather than the sort, makes the order random', () => {
		const params = convertToParamMap({ q: 'hu_tao order:random', seed: '42' });

		expect(browseQueryFrom(params, false)).toEqual({ ...DEFAULT_QUERY, search: 'hu_tao order:random', seed: 42 });
		expect(browseQueryFrom(convertToParamMap({ q: 'hu_tao', seed: '42' }), false).seed).toBe(0);
	});

	it("starts a random order again from 0 when its seed is too big for the API's 32-bit seed", () => {
		const params = convertToParamMap({ sort: 'random', seed: String(2 ** 31) });

		expect(browseQueryFrom(params, false)).toEqual({ ...DEFAULT_QUERY, sort: 'random', seed: 0 });
	});
});

describe('withSearch', () => {
	it("replaces the search and keeps the grid's other choices, but not its sort when the search has an order of its own", () => {
		const browsing: BrowseQuery = { ...DEFAULT_QUERY, sort: 'size', media: ['video'], show: 'inbox', search: 'hu_tao order:random', seed: 9 };

		expect(withSearch(browsing, 'raiden_shogun')).toEqual({ ...browsing, search: 'raiden_shogun' });
		expect(withSearch(browsing, 'raiden_shogun order:tagcount')).toEqual({ ...browsing, sort: 'newest', search: 'raiden_shogun order:tagcount' });
	});
});
