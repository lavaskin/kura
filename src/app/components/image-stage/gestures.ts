import { panned, Point, View, zoomedAt } from './zoom';

export type Swipe = 'previous' | 'next';

export interface Neighbours {
	previous: boolean;
	next: boolean;
}

const STEP_SHARE = 1 / 3;
const END_PULL = 1 / 3;
const EDGE_SHARE = 1 / 4;

export function tappedEdge(x: number, width: number): Swipe | null {
	if (width <= 0) return null;
	if (x < width * EDGE_SHARE) return 'previous';
	if (x > width * (1 - EDGE_SHARE)) return 'next';
	return null;
}

export function dragged(moved: number, neighbours: Neighbours): number {
	return neighbours[moved < 0 ? 'next' : 'previous'] ? moved : moved * END_PULL;
}

export function swiped(offset: number, width: number, neighbours: Neighbours, view: View): Swipe | null {
	if (view.scale > 1 || width <= 0 || Math.abs(offset) < width * STEP_SHARE) return null;
	const swipe = offset < 0 ? 'next' : 'previous';
	return neighbours[swipe] ? swipe : null;
}

export type Pair = readonly [Point, Point];

function distance([a, b]: Pair): number {
	return Math.hypot(a.x - b.x, a.y - b.y);
}

function midpoint([a, b]: Pair): Point {
	return { x: (a.x + b.x) / 2, y: (a.y + b.y) / 2 };
}

export function pinched(view: View, before: Pair, after: Pair): View {
	const from = distance(before);
	if (from === 0) return view;
	const start = midpoint(before);
	const end = midpoint(after);
	return panned(zoomedAt(view, distance(after) / from, start), { x: end.x - start.x, y: end.y - start.y });
}
