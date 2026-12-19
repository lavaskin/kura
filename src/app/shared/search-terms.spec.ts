import { isTerm, termCompletions, termHint } from './search-terms';

describe('termCompletions', () => {
	it("completes terms after two letters, a term's values after its colon and the last of a list, and rating only with ratings on", () => {
		expect(termCompletions('i', true)).toEqual([]);
		expect(termCompletions('in', true).map((term) => term.term)).toEqual(['inbox']);
		expect(termCompletions('ra', true).map((term) => term.term)).toEqual(['rating:']);
		expect(termCompletions('ra', false)).toEqual([]);
		expect(termCompletions('rating:q,e', true).map((term) => term.term)).toEqual(['rating:q,explicit']);
		expect(termCompletions('rating:e', false)).toEqual([]);
		expect(termCompletions('Order:r', true).map((term) => term.term)).toEqual(['order:resolution', 'order:random']);
		expect(termCompletions('order:size,r', true)).toEqual([]);
		expect(termCompletions('width:', true)).toEqual([]);
	});

	it("knows only kura's own terms (regression: constructor: threw reading the object's prototype)", () => {
		expect(termCompletions('constructor:', true)).toEqual([]);
		expect(termHint('__proto__:')).toBeNull();
		expect(isTerm('toString:')).toBe(false);
	});
});
