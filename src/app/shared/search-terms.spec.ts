import { isTerm, termCompletions, termHint } from './search-terms';

describe('termCompletions', () => {
	it("completes terms after two letters, a term's values after its colon and the last of a list, rating only with ratings on, and suggestions only with suggestions on", () => {
		expect(termCompletions('i', true, true)).toEqual([]);
		expect(termCompletions('in', true, true).map((term) => term.term)).toEqual(['inbox']);
		expect(termCompletions('ra', true, true).map((term) => term.term)).toEqual(['rating:']);
		expect(termCompletions('ra', false, true)).toEqual([]);
		expect(termCompletions('rating:q,e', true, true).map((term) => term.term)).toEqual(['rating:q,explicit']);
		expect(termCompletions('rating:e', false, true)).toEqual([]);
		expect(termCompletions('su', true, true).map((term) => term.term)).toEqual(['suggestions']);
		expect(termCompletions('su', true, false)).toEqual([]);
		expect(termCompletions('Order:r', true, true).map((term) => term.term)).toEqual(['order:resolution', 'order:random']);
		expect(termCompletions('order:size,r', true, true)).toEqual([]);
		expect(termCompletions('se', true, true).map((term) => term.term)).toEqual(['set:']);
		expect(termCompletions('set:', true, true).map((term) => term.term)).toEqual(['set:any', 'set:none']);
		expect(termCompletions('set:a', true, true).map((term) => term.term)).toEqual(['set:any']);
		expect(termCompletions('width:', true, true)).toEqual([]);
		expect(termCompletions('fi', true, true).map((term) => term.term)).toEqual(['file:']);
		expect(termCompletions('file:', true, true)).toEqual([]);
	});

	it("knows only kura's own terms (regression: constructor: threw reading the object's prototype)", () => {
		expect(termCompletions('constructor:', true, true)).toEqual([]);
		expect(termHint('__proto__:')).toBeNull();
		expect(isTerm('toString:')).toBe(false);
	});
});
