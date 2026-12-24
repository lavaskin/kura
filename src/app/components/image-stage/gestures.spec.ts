import { dragged, pinched, swiped, tappedEdge } from './gestures';
import { FIT, zoomedAt } from './zoom';

const BOTH = { previous: true, next: true };

describe('swiped', () => {
	it('steps to the next image from a third of the width to the left, and the previous from a third to the right', () => {
		expect(swiped(-100, 300, BOTH, FIT)).toBe('next');
		expect(swiped(100, 300, BOTH, FIT)).toBe('previous');
	});

	it('springs back when let go short of a third of the width', () => {
		expect(swiped(-99, 300, BOTH, FIT)).toBeNull();
		expect(swiped(99, 300, BOTH, FIT)).toBeNull();
	});

	it('springs back at either end of the grid', () => {
		expect(swiped(-200, 300, { previous: true, next: false }, FIT)).toBeNull();
		expect(swiped(200, 300, { previous: false, next: true }, FIT)).toBeNull();
	});

	it("doesn't step while the image is zoomed in", () => {
		expect(swiped(-200, 300, BOTH, zoomedAt(FIT, 2, { x: 0, y: 0 }))).toBeNull();
	});
});

describe('pinched', () => {
	it('scales by how far the fingers spread, keeping the point between them where it was', () => {
		const view = pinched(FIT, [{ x: 40, y: 10 }, { x: 80, y: 10 }], [{ x: 20, y: 10 }, { x: 100, y: 10 }]);

		expect(view.scale).toBeCloseTo(2);
		expect(view.x + 60 * view.scale).toBeCloseTo(60);
		expect(view.y + 10 * view.scale).toBeCloseTo(10);
	});

	it('moves the image with the fingers as they move together', () => {
		const zoomed = zoomedAt(FIT, 2, { x: 0, y: 0 });

		expect(pinched(zoomed, [{ x: 0, y: 0 }, { x: 50, y: 0 }], [{ x: 10, y: 20 }, { x: 60, y: 20 }])).toEqual({ scale: 2, x: 10, y: 20 });
	});

	it('goes back to fitting the window rather than shrinking past it', () => {
		expect(pinched(FIT, [{ x: -100, y: 0 }, { x: 100, y: 0 }], [{ x: -10, y: 0 }, { x: 10, y: 0 }])).toEqual(FIT);
	});

	it('stops at the largest zoom', () => {
		expect(pinched(FIT, [{ x: 0, y: 0 }, { x: 1, y: 0 }], [{ x: -500, y: 0 }, { x: 500, y: 0 }]).scale).toBe(16);
	});
});

describe('dragged', () => {
	it('follows the finger towards an image there is', () => {
		expect(dragged(-90, BOTH)).toBe(-90);
		expect(dragged(90, BOTH)).toBe(90);
	});

	it('pulls a third as far towards an end of the grid', () => {
		expect(dragged(-90, { previous: true, next: false })).toBe(-30);
		expect(dragged(90, { previous: false, next: true })).toBe(30);
	});
});

describe('tappedEdge', () => {
	it('steps back from the left quarter and forward from the right quarter', () => {
		expect(tappedEdge(99, 400)).toBe('previous');
		expect(tappedEdge(301, 400)).toBe('next');
	});

	it('leaves a tap between them to the bars and zooming', () => {
		expect(tappedEdge(100, 400)).toBeNull();
		expect(tappedEdge(200, 400)).toBeNull();
		expect(tappedEdge(300, 400)).toBeNull();
	});
});
