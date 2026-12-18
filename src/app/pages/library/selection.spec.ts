import { Selection } from './selection';

describe('Selection', () => {
	const order = [10, 11, 12, 13, 14, 15];

	it('adds the range from the last Ctrl+clicked image, in either direction, to what was chosen', () => {
		const selection = new Selection(() => order);
		selection.toggle(15);
		selection.toggle(12);

		selection.extendTo(10);

		expect([...selection.ids()].sort()).toEqual([10, 11, 12, 15]);
		selection.toggle(13);
		selection.extendTo(14);
		expect([...selection.ids()].sort()).toEqual([10, 11, 12, 13, 14, 15]);
	});

	it("chooses just the one image when there's no Ctrl+clicked image to start a range from, and starts from it next", () => {
		const selection = new Selection(() => order);

		selection.extendTo(12);
		expect([...selection.ids()]).toEqual([12]);
		selection.extendTo(14);
		expect([...selection.ids()].sort()).toEqual([12, 13, 14]);

		selection.remove([12]);
		selection.extendTo(11);
		expect([...selection.ids()].sort()).toEqual([11, 13, 14]);

		selection.clear();
		selection.extendTo(15);
		expect([...selection.ids()]).toEqual([15]);
	});
});
