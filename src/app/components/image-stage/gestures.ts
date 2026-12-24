import { FIT, panned, Point, View, zoomedAt } from './zoom';

export type Swipe = 'previous' | 'next';

export interface Neighbours {
	previous: boolean;
	next: boolean;
}

export const DOUBLE_TAP_MS = 300;

const STEP_SHARE = 1 / 3;
const END_PULL = 1 / 3;
const EDGE_SHARE = 1 / 4;
const SWIPE_SLOP = 10;
const DOUBLE_TAP_DISTANCE = 30;
const TAP_ZOOM = 2;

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

export interface Stage {
	view: View;
	width: number;
	neighbours: Neighbours;
	zoomable: boolean;
}

export type TouchAction =
	| { kind: 'none' }
	| { kind: 'view'; view: View }
	| { kind: 'offset'; offset: number }
	| { kind: 'springBack' }
	| { kind: 'cancel' }
	| { kind: 'step'; to: Swipe }
	| { kind: 'zoom'; view: View }
	| { kind: 'tap' };

type Mode = 'none' | 'tap' | 'swipe' | 'pan' | 'pinch';

const NONE: TouchAction = { kind: 'none' };

export class TouchGestures {
	private readonly pointers = new Map<number, Point>();
	private mode: Mode = 'none';
	private start: Point = { x: 0, y: 0 };
	private offset = 0;
	private lastTap: { at: Point; time: number } | null = null;

	constructor(private readonly stage: () => Stage) {}

	get panning(): boolean {
		return this.mode === 'pan';
	}

	tracks(pointerId: number): boolean {
		return this.pointers.has(pointerId);
	}

	down(pointerId: number, at: Point): TouchAction {
		this.pointers.set(pointerId, at);
		if (this.pointers.size === 1) {
			this.mode = 'tap';
			this.start = at;
			return NONE;
		}
		this.lastTap = null;
		this.offset = 0;
		this.mode = this.pointers.size === 2 && this.stage().zoomable ? 'pinch' : 'none';
		return { kind: 'cancel' };
	}

	move(pointerId: number, at: Point): TouchAction {
		const before = this.pair();
		const last = this.pointers.get(pointerId) ?? at;
		this.pointers.set(pointerId, at);
		const stage = this.stage();
		if (this.mode === 'pinch') {
			const after = this.pair();
			return before && after ? { kind: 'view', view: pinched(stage.view, before, after) } : NONE;
		}
		if (this.pointers.size !== 1) return NONE;
		if (this.mode === 'tap') {
			if (Math.hypot(at.x - this.start.x, at.y - this.start.y) < SWIPE_SLOP) return NONE;
			this.mode = stage.view.scale > 1 ? 'pan' : 'swipe';
		}
		if (this.mode === 'pan') return { kind: 'view', view: panned(stage.view, { x: at.x - last.x, y: at.y - last.y }) };
		if (this.mode !== 'swipe') return NONE;
		this.offset = dragged(at.x - this.start.x, stage.neighbours);
		return { kind: 'offset', offset: this.offset };
	}

	up(pointerId: number, at: Point, time: number, cancelled = false): TouchAction {
		if (!this.pointers.delete(pointerId)) return NONE;
		const stage = this.stage();
		if (this.pointers.size > 0) {
			if (this.mode === 'pinch') this.mode = stage.view.scale > 1 ? 'pan' : 'none';
			[this.start] = this.pointers.values();
			return NONE;
		}
		const mode = this.mode;
		const offset = this.offset;
		this.mode = 'none';
		this.offset = 0;
		if (mode === 'swipe') {
			const to = cancelled ? null : swiped(offset, stage.width, stage.neighbours, stage.view);
			return to ? { kind: 'step', to } : { kind: 'springBack' };
		}
		if (mode !== 'tap' || cancelled) return NONE;
		const edge = tappedEdge(at.x + stage.width / 2, stage.width);
		if (edge) {
			this.lastTap = null;
			return stage.neighbours[edge] ? { kind: 'step', to: edge } : { kind: 'cancel' };
		}
		return this.tapped(at, time, stage);
	}

	private tapped(at: Point, time: number, stage: Stage): TouchAction {
		const last = this.lastTap;
		if (last && time - last.time < DOUBLE_TAP_MS && Math.hypot(at.x - last.at.x, at.y - last.at.y) < DOUBLE_TAP_DISTANCE) {
			this.lastTap = null;
			if (!stage.zoomable) return { kind: 'zoom', view: stage.view };
			return { kind: 'zoom', view: stage.view.scale > 1 ? FIT : zoomedAt(stage.view, TAP_ZOOM, at) };
		}
		this.lastTap = { at, time };
		return { kind: 'tap' };
	}

	private pair(): Pair | null {
		if (this.pointers.size !== 2) return null;
		const [a, b] = this.pointers.values();
		return [a, b];
	}
}
