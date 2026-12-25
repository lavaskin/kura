import { quoted, replaceWord, searchOrder, searchTermFor, searchTokens, withoutOrder, wordAt } from './search';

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

	it('read an order in quotes as the API does (regression: the sort menu showed another order than the one searched for)', () => {
		expect(searchOrder('hu_tao "order:random"')).toBe('random');
		expect(withoutOrder('hu_tao "Order:Random"')).toBe('hu_tao');
	});

	it("know only kura's own orders (regression: order:constructor read the object's prototype)", () => {
		expect(searchOrder('order:constructor')).toBeNull();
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

describe('quoted', () => {
	it.each(['to "sort"', '_tosort\\', 'a\\"b', 'two  spaces'])('gives a term a search reads back as %s (regression: Triage them broke on an inbox folder with a quote in its name)', (folder) => {
		expect(searchTokens(`folder:${quoted(folder)} inbox`).map((token) => token.unquoted)).toEqual([`folder:${folder}`, 'inbox']);
	});
});

describe('searchTermFor', () => {
	it('quotes a tag whose name has a quote, so a search reads it as one term', () => {
		expect(searchTermFor('hu_tao')).toBe('hu_tao');
		expect(searchTermFor('\\m/')).toBe('\\m/');
		expect(searchTermFor('say_"hi"')).toBe('"say_\\"hi\\""');
	});
});
