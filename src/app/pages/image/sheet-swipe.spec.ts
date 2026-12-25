import { describe, expect, it } from 'vitest';
import { SheetSwipe, shouldDismissSheet } from './sheet-swipe';

describe('shouldDismissSheet', () => {
	it('dismisses past a third of a short sheet and caps at 120px on a tall one', () => {
		expect(shouldDismissSheet(79, 240, 0)).toBe(false);
		expect(shouldDismissSheet(80, 240, 0)).toBe(true);
		expect(shouldDismissSheet(119, 600, 0)).toBe(false);
		expect(shouldDismissSheet(120, 600, 0)).toBe(true);
	});

	it('dismisses a fast downward flick past 30px, never a tiny or upward one', () => {
		expect(shouldDismissSheet(29, 600, 1.2)).toBe(false);
		expect(shouldDismissSheet(30, 600, 0.5)).toBe(true);
		expect(shouldDismissSheet(30, 600, 0.4)).toBe(false);
		expect(shouldDismissSheet(0, 600, 2)).toBe(false);
	});
});

describe('SheetSwipe', () => {
	it('drags down from the handle and dismisses past the threshold', () => {
		const swipe = new SheetSwipe();
		swipe.start({ x: 100, y: 200 }, 0, true);
		expect(swipe.move({ x: 100, y: 205 }, 16, false)).toEqual({ kind: 'none' });
		expect(swipe.move({ x: 100, y: 240 }, 100, false)).toEqual({ kind: 'offset', offset: 40 });
		expect(swipe.dragging).toBe(true);
		expect(swipe.move({ x: 100, y: 340 }, 400, false)).toEqual({ kind: 'offset', offset: 140 });
		expect(swipe.end(600, 550)).toEqual({ kind: 'dismiss' });
		expect(swipe.dragging).toBe(false);
	});

	it('springs back when released short of the threshold or after pausing a short flick', () => {
		const swipe = new SheetSwipe();
		swipe.start({ x: 100, y: 200 }, 0, true);
		expect(swipe.move({ x: 100, y: 260 }, 30, true)).toEqual({ kind: 'offset', offset: 60 });
		expect(swipe.end(600, 200)).toEqual({ kind: 'springBack' });
	});

	it('dismisses a quick downward flick when released straight away', () => {
		const swipe = new SheetSwipe();
		swipe.start({ x: 100, y: 200 }, 0, true);
		expect(swipe.move({ x: 100, y: 250 }, 40, true)).toEqual({ kind: 'offset', offset: 50 });
		expect(swipe.end(600, 50)).toEqual({ kind: 'dismiss' });
	});

	it('only drags from the body when scrolled to the top and moving down', () => {
		const scrolled = new SheetSwipe();
		scrolled.start({ x: 100, y: 200 }, 0, false);
		expect(scrolled.move({ x: 100, y: 260 }, 50, false)).toEqual({ kind: 'none' });
		expect(scrolled.dragging).toBe(false);
		expect(scrolled.end(600, 60)).toEqual({ kind: 'none' });

		const upward = new SheetSwipe();
		upward.start({ x: 100, y: 200 }, 0, false);
		expect(upward.move({ x: 100, y: 180 }, 50, true)).toEqual({ kind: 'none' });
		expect(upward.move({ x: 100, y: 320 }, 100, true)).toEqual({ kind: 'none' });
		expect(upward.dragging).toBe(false);

		const atTop = new SheetSwipe();
		atTop.start({ x: 100, y: 200 }, 0, false);
		expect(atTop.move({ x: 100, y: 250 }, 40, true)).toEqual({ kind: 'offset', offset: 50 });
		expect(atTop.dragging).toBe(true);
	});

	it('clamps upward reversal to zero and ignores horizontal drags', () => {
		const swipe = new SheetSwipe();
		swipe.start({ x: 100, y: 200 }, 0, true);
		expect(swipe.move({ x: 100, y: 240 }, 40, true)).toEqual({ kind: 'offset', offset: 40 });
		expect(swipe.move({ x: 100, y: 180 }, 80, true)).toEqual({ kind: 'offset', offset: 0 });
		expect(swipe.end(600, 90)).toEqual({ kind: 'springBack' });

		const horizontal = new SheetSwipe();
		horizontal.start({ x: 100, y: 200 }, 0, true);
		expect(horizontal.move({ x: 140, y: 215 }, 40, true)).toEqual({ kind: 'none' });
		expect(horizontal.dragging).toBe(false);
	});

	it('springs back on cancel during a drag', () => {
		const swipe = new SheetSwipe();
		swipe.start({ x: 100, y: 200 }, 0, true);
		swipe.move({ x: 100, y: 350 }, 50, true);
		expect(swipe.end(600, 60, true)).toEqual({ kind: 'springBack' });

		swipe.start({ x: 100, y: 200 }, 0, true);
		swipe.move({ x: 100, y: 280 }, 50, true);
		expect(swipe.cancel()).toEqual({ kind: 'springBack' });
	});
});
