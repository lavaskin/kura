import { isTerm, termCompletions, termHint } from './search-terms';

const ON = { ratings: true, suggestions: true };

describe('termCompletions', () => {
	it("completes terms after two letters, a term's values after its colon and the last of a list, rating only with ratings on, and suggestions only with suggestions on", () => {
		expect(termCompletions('i', ON)).toEqual([]);
		expect(termCompletions('in', ON).map((term) => term.term)).toEqual(['inbox']);
		expect(termCompletions('ra', ON).map((term) => term.term)).toEqual(['rating:']);
		expect(termCompletions('ra', { ...ON, ratings: false })).toEqual([]);
		expect(termCompletions('rating:q,e', ON).map((term) => term.term)).toEqual(['rating:q,explicit']);
		expect(termCompletions('rating:e', { ...ON, ratings: false })).toEqual([]);
		expect(termCompletions('su', ON).map((term) => term.term)).toEqual(['suggestions']);
		expect(termCompletions('su', { ...ON, suggestions: false })).toEqual([]);
		expect(termCompletions('Order:r', ON).map((term) => term.term)).toEqual(['order:resolution', 'order:random']);
		expect(termCompletions('order:size,r', ON)).toEqual([]);
		expect(termCompletions('se', ON).map((term) => term.term)).toEqual(['set:']);
		expect(termCompletions('set:', ON).map((term) => term.term)).toEqual(['set:any', 'set:none']);
		expect(termCompletions('set:a', ON).map((term) => term.term)).toEqual(['set:any']);
		expect(termCompletions('width:', ON)).toEqual([]);
		expect(termCompletions('fi', ON).map((term) => term.term)).toEqual(['file:']);
		expect(termCompletions('file:', ON)).toEqual([]);
	});

	it("knows only kura's own terms (regression: constructor: threw reading the object's prototype)", () => {
		expect(termCompletions('constructor:', ON)).toEqual([]);
		expect(termHint('__proto__:')).toBeNull();
		expect(isTerm('toString:')).toBe(false);
	});
});
