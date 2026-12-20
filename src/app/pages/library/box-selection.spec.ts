import { boxBetween, GridLayout, tilesInBox } from './box-selection';

describe('tilesInBox', () => {
	const layout: GridLayout = { width: 316, columns: 3, rowHeight: 108, gap: 8, tiles: 7 };

	it('takes every tile the box touches, in either direction it was dragged, and none whose gap it only crosses', () => {
		expect(tilesInBox(boxBetween(150, 150, 50, 50), layout)).toEqual([0, 1, 3, 4]);
		expect(tilesInBox(boxBetween(101, 10, 107, 300), layout)).toEqual([]);
		expect(tilesInBox(boxBetween(10, 101, 300, 107), layout)).toEqual([]);
	});

	it('stops at the last tile of a row that is only partly filled', () => {
		expect(tilesInBox(boxBetween(10, 200, 310, 330), layout)).toEqual([3, 4, 5, 6]);
		expect(tilesInBox(boxBetween(10, 500, 310, 900), layout)).toEqual([]);
	});
});
