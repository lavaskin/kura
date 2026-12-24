import { dragged, pinched, Stage, swiped, tappedEdge, TouchGestures } from './gestures';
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

describe('TouchGestures', () => {
	let stage: Stage;
	let touches: TouchGestures;

	beforeEach(() => {
		stage = { view: FIT, width: 400, neighbours: BOTH, zoomable: true };
		touches = new TouchGestures(() => stage);
	});

	function tap(x: number, time: number): ReturnType<TouchGestures['up']> {
		touches.down(1, { x, y: 0 });
		return touches.up(1, { x, y: 0 }, time);
	}

	it('takes a finger that moves less than the slop as a tap, and a second tap soon after and near it as a double tap', () => {
		touches.down(1, { x: 0, y: 0 });
		expect(touches.move(1, { x: 9, y: 0 })).toEqual({ kind: 'none' });
		expect(touches.up(1, { x: 9, y: 0 }, 0)).toEqual({ kind: 'tap' });

		expect(tap(20, 299)).toEqual({ kind: 'zoom', view: zoomedAt(FIT, 2, { x: 20, y: 0 }) });
	});

	it('takes a second tap after the double tap window, or too far away, as a tap of its own', () => {
		tap(0, 0);
		expect(tap(0, 300)).toEqual({ kind: 'tap' });
		expect(tap(30, 400)).toEqual({ kind: 'tap' });
	});

	it('zooms a double tap back to fitting when zoomed in, and leaves a video as it is', () => {
		stage.view = zoomedAt(FIT, 2, { x: 0, y: 0 });
		tap(0, 0);
		expect(tap(0, 100)).toEqual({ kind: 'zoom', view: FIT });

		stage = { ...stage, view: FIT, zoomable: false };
		tap(0, 1000);
		expect(tap(0, 1100)).toEqual({ kind: 'zoom', view: FIT });
	});

	it('steps from a tap on either edge, and only cancels at an end of the grid', () => {
		expect(tap(-150, 0)).toEqual({ kind: 'step', to: 'previous' });
		stage.neighbours = { previous: true, next: false };
		expect(tap(150, 1000)).toEqual({ kind: 'cancel' });
	});

	it('steps when a swipe is let go past a third of the width, and springs back when the swipe is cancelled', () => {
		touches.down(1, { x: 100, y: 0 });
		expect(touches.move(1, { x: -40, y: 0 })).toEqual({ kind: 'offset', offset: -140 });
		expect(touches.up(1, { x: -40, y: 0 }, 0)).toEqual({ kind: 'step', to: 'next' });

		touches.down(1, { x: 100, y: 0 });
		touches.move(1, { x: -40, y: 0 });
		expect(touches.up(1, { x: -40, y: 0 }, 0, true)).toEqual({ kind: 'springBack' });
	});

	it('pans rather than swipes while zoomed in', () => {
		stage.view = zoomedAt(FIT, 2, { x: 0, y: 0 });
		touches.down(1, { x: 0, y: 0 });
		touches.move(1, { x: 20, y: 0 });

		expect(touches.panning).toBe(true);
		expect(touches.move(1, { x: 50, y: 10 })).toEqual({ kind: 'view', view: { scale: 2, x: 30, y: 10 } });
		expect(touches.up(1, { x: 50, y: 10 }, 0)).toEqual({ kind: 'none' });
		expect(touches.panning).toBe(false);
	});

	it('cancels a swipe for a second finger, pinches with both, then pans with the one left only if zoomed in', () => {
		touches.down(1, { x: -20, y: 0 });
		touches.move(1, { x: -40, y: 0 });
		expect(touches.down(2, { x: 20, y: 0 })).toEqual({ kind: 'cancel' });

		const pinch = touches.move(2, { x: 60, y: 0 });
		expect(pinch).toEqual({ kind: 'view', view: pinched(FIT, [{ x: -40, y: 0 }, { x: 20, y: 0 }], [{ x: -40, y: 0 }, { x: 60, y: 0 }]) });
		stage.view = pinch.kind === 'view' ? pinch.view : FIT;
		touches.up(2, { x: 60, y: 0 }, 0);
		expect(touches.move(1, { x: -30, y: 0 })).toEqual({ kind: 'view', view: { ...stage.view, x: stage.view.x + 10 } });

		touches.up(1, { x: -30, y: 0 }, 0);
		stage.view = FIT;
		touches.down(1, { x: 0, y: 0 });
		touches.down(2, { x: 40, y: 0 });
		touches.up(2, { x: 40, y: 0 }, 0);
		expect(touches.move(1, { x: 100, y: 0 })).toEqual({ kind: 'none' });
		expect(touches.up(1, { x: 100, y: 0 }, 0)).toEqual({ kind: 'none' });
	});

	it("doesn't pinch a video", () => {
		stage.zoomable = false;
		touches.down(1, { x: 0, y: 0 });
		touches.down(2, { x: 40, y: 0 });
		expect(touches.move(2, { x: 100, y: 0 })).toEqual({ kind: 'none' });
	});
});
