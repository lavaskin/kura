import { Point } from '@app/components/image-stage/zoom';

const SLOP = 10;
const DISMISS_SHARE = 1 / 3;
const MAX_DISMISS_DISTANCE = 120;
const FLICK_VELOCITY = 0.5;
const FLICK_MIN_DISTANCE = 30;
const FLICK_PAUSE_MS = 100;

export type SheetSwipeAction =
	| { kind: 'none' }
	| { kind: 'offset'; offset: number }
	| { kind: 'springBack' }
	| { kind: 'dismiss' };

type Mode = 'idle' | 'pending' | 'dragging' | 'scrolling';

const NONE: SheetSwipeAction = { kind: 'none' };

export function shouldDismissSheet(offset: number, height: number, velocity: number): boolean {
	if (offset <= 0) return false;
	if (velocity >= FLICK_VELOCITY && offset >= FLICK_MIN_DISTANCE) return true;
	const threshold = height > 0 ? Math.min(height * DISMISS_SHARE, MAX_DISMISS_DISTANCE) : MAX_DISMISS_DISTANCE;
	return offset >= threshold;
}

export class SheetSwipe {
	private mode: Mode = 'idle';
	private startAt: Point = { x: 0, y: 0 };
	private lastAt: Point = { x: 0, y: 0 };
	private lastTime = 0;
	private fromHandle = false;
	private offset = 0;
	private velocity = 0;

	get dragging(): boolean {
		return this.mode === 'dragging';
	}

	start(at: Point, time: number, fromHandle: boolean): void {
		this.mode = 'pending';
		this.startAt = at;
		this.lastAt = at;
		this.lastTime = time;
		this.fromHandle = fromHandle;
		this.offset = 0;
		this.velocity = 0;
	}

	move(at: Point, time: number, atScrollTop: boolean): SheetSwipeAction {
		if (this.mode === 'idle' || this.mode === 'scrolling') return NONE;
		const dx = at.x - this.startAt.x;
		const dy = at.y - this.startAt.y;
		if (this.mode === 'pending') {
			if (Math.hypot(dx, dy) < SLOP) return NONE;
			if (dy > 0 && Math.abs(dy) >= Math.abs(dx) && (this.fromHandle || atScrollTop)) {
				this.mode = 'dragging';
			} else {
				this.mode = 'scrolling';
				return NONE;
			}
		}
		const dt = time - this.lastTime;
		if (dt > 0) this.velocity = (at.y - this.lastAt.y) / dt;
		this.lastAt = at;
		this.lastTime = time;
		this.offset = Math.max(0, dy);
		return { kind: 'offset', offset: this.offset };
	}

	end(height: number, time: number, cancelled = false): SheetSwipeAction {
		if (this.mode !== 'dragging') {
			this.reset();
			return NONE;
		}
		const offset = this.offset;
		const velocity = time - this.lastTime > FLICK_PAUSE_MS ? 0 : this.velocity;
		this.reset();
		if (!cancelled && shouldDismissSheet(offset, height, velocity)) return { kind: 'dismiss' };
		return { kind: 'springBack' };
	}

	cancel(): SheetSwipeAction {
		const wasDragging = this.mode === 'dragging' && this.offset > 0;
		this.reset();
		return wasDragging ? { kind: 'springBack' } : NONE;
	}

	reset(): void {
		this.mode = 'idle';
		this.offset = 0;
		this.velocity = 0;
	}
}
