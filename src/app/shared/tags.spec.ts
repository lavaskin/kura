import { nameWithoutPrefix } from './tags';

describe('nameWithoutPrefix', () => {
	const categories = [
		{ name: 'character', prefixes: ['char'] },
		{ name: 'body_style', prefixes: [] },
	];

	it.each([
		['Hu Tao', 'hu_tao'],
		['character:hu tao', 'hu_tao'],
		['char:hu_tao', 'hu_tao'],
		['body style:coupe', 'coupe'],
		['re:zero', 're:zero'],
		[':d', ':d'],
	])('reads %s as %s', (typed, name) => {
		expect(nameWithoutPrefix(typed, categories)).toBe(name);
	});

	it.each(['character: hu tao', 'character :hu_tao', ' Character : Hu Tao '])(
		"reads %s as hu_tao (regression: a space beside the prefix's colon became part of the name or the prefix)",
		(typed) => {
			expect(nameWithoutPrefix(typed, categories)).toBe('hu_tao');
		},
	);
});
