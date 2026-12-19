import { isTerm, replaceWord, searchOrder, searchTermFor, searchTokens, termCompletions, termHint, withoutOrder, wordAt } from './search';

describe('searchTokens', () => {
	it('splits on spaces outside quotes, where an escaped quote stays inside', () => {
		const text = ' hu_tao  folder:"blue archive/say \\"hi\\"" -rating:e folder:"unclosed  end';

		expect(searchTokens(text).map((token) => token.text)).toEqual([
			'hu_tao',
			'folder:"blue archive/say \\"hi\\""',
			'-rating:e',
			'folder:"unclosed  end',
		]);
	});
});

describe('searchOrder and withoutOrder', () => {
	it('read and take out the order a search gives, and nothing in quotes', () => {
		const text = 'hu_tao Order:Random folder:"order:size"';

		expect(searchOrder(text)).toBe('random');
		expect(searchOrder('hu_tao order:added_asc')).toBe('oldest');
		expect(searchOrder('hu_tao order:sideways')).toBeNull();
		expect(withoutOrder(text)).toBe('hu_tao folder:"order:size"');
	});

	it('read an order in quotes as the API does, which once left the sort menu showing another order', () => {
		expect(searchOrder('hu_tao "order:random"')).toBe('random');
		expect(withoutOrder('hu_tao "Order:Random"')).toBe('hu_tao');
	});
});

describe('wordAt and replaceWord', () => {
	it('replace the word the caret is in, keeping its - or ~ and adding a space after a finished one', () => {
		const text = 'hu_tao -swim rating:';

		const excluded = wordAt(text, 10);
		expect(excluded).toEqual({ start: 7, end: 12, operator: '-', word: 'swim' });
		expect(replaceWord(text, excluded, 'swimsuit', true)).toEqual({ text: 'hu_tao -swimsuit rating:', caret: 17 });
		expect(replaceWord(text, wordAt(text, text.length), 'rating:q', true)).toEqual({ text: 'hu_tao -swim rating:q ', caret: 22 });
		expect(replaceWord('ra', wordAt('ra', 2), 'rating:', false)).toEqual({ text: 'rating:', caret: 7 });
	});

	it('start a new word after a space', () => {
		const word = wordAt('hu_tao ', 7);

		expect(word).toEqual({ start: 7, end: 7, operator: '', word: '' });
		expect(replaceWord('hu_tao ', word, 'inbox', true)).toEqual({ text: 'hu_tao inbox ', caret: 13 });
	});
});

describe('termCompletions', () => {
	it("completes terms after two letters, a term's values after its colon and the last of a list, and rating only with ratings on", () => {
		expect(termCompletions('i', true)).toEqual([]);
		expect(termCompletions('in', true).map((term) => term.term)).toEqual(['inbox']);
		expect(termCompletions('ra', true).map((term) => term.term)).toEqual(['rating:']);
		expect(termCompletions('ra', false)).toEqual([]);
		expect(termCompletions('rating:q,e', true).map((term) => term.term)).toEqual(['rating:q,explicit']);
		expect(termCompletions('rating:e', false)).toEqual([]);
		expect(termCompletions('Order:r', true).map((term) => term.term)).toEqual(['order:resolution', 'order:random']);
		expect(termCompletions('width:', true)).toEqual([]);
	});

	it("knows only kura's own terms, where constructor: once threw reading the object's prototype", () => {
		expect(termCompletions('constructor:', true)).toEqual([]);
		expect(termHint('__proto__:')).toBeNull();
		expect(isTerm('toString:')).toBe(false);
		expect(searchOrder('order:constructor')).toBeNull();
	});
});

describe('searchTermFor', () => {
	it('quotes a tag whose name has a quote, so a search reads it as one term', () => {
		expect(searchTermFor('hu_tao')).toBe('hu_tao');
		expect(searchTermFor('\\m/')).toBe('\\m/');
		expect(searchTermFor('say_"hi"')).toBe('"say_\\"hi\\""');
	});
});
