import { FIT, panned, zoomedAt } from './zoom';

describe('zoom', () => {
	it('keeps the point under the cursor where it was as it zooms', () => {
		const cursor = { x: 120, y: -40 };
		const before = zoomedAt(FIT, 2, { x: 0, y: 0 });
		const after = zoomedAt(before, 1.5, cursor);

		const underCursor = { x: (cursor.x - before.x) / before.scale, y: (cursor.y - before.y) / before.scale };
		expect(after.x + underCursor.x * after.scale).toBeCloseTo(cursor.x);
		expect(after.y + underCursor.y * after.scale).toBeCloseTo(cursor.y);
	});

	it('goes back to fitting the window, centred, rather than zooming out past it', () => {
		const zoomed = panned(zoomedAt(FIT, 3, { x: 50, y: 50 }), { x: 30, y: -20 });

		expect(zoomedAt(zoomed, 0.1, { x: -200, y: 10 })).toEqual(FIT);
	});

	it("doesn't pan an image that fits the window", () => {
		expect(panned(FIT, { x: 10, y: 10 })).toEqual(FIT);
	});
});
