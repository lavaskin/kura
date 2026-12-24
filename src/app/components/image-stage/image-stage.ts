import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, DestroyRef, effect, ElementRef, inject, input, output, signal, untracked } from '@angular/core';
import { LibraryImage } from '@app/models/library-image';
import { ImagesService } from '@app/services/images.service';
import { Zoom } from '@app/shared/keys';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideChevronLeft, lucideChevronRight } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { dragged, Neighbours, Pair, pinched, Swipe, swiped, tappedEdge } from './gestures';
import { FIT, panned, Point, View, zoomedAt } from './zoom';

const ZOOM_STEP = 1.25;
const CENTRE: Point = { x: 0, y: 0 };
const SWIPE_SLOP = 10;
const DOUBLE_TAP_MS = 300;
const DOUBLE_TAP_DISTANCE = 30;
const TAP_ZOOM = 2;
const SLIDE_MS = 200;
const SLIDE_GAP = 16;

type Gesture = 'none' | 'tap' | 'swipe' | 'pan' | 'pinch';

function pointOf(event: MouseEvent): Point {
	return { x: event.clientX, y: event.clientY };
}

@Component({
	selector: 'kura-image-stage',
	imports: [NgIcon, NgTemplateOutlet, HlmButtonImports],
	providers: [provideIcons({ lucideChevronLeft, lucideChevronRight })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: {
		class: 'relative flex min-w-0 flex-1 touch-none flex-col overflow-hidden',
		'[class.cursor-grab]': 'view().scale > 1 && !dragging()',
		'[class.cursor-grabbing]': 'dragging()',
		'(wheel)': 'wheel($event)',
		'(pointerdown)': 'pointerDown($event)',
		'(pointermove)': 'pointerMove($event)',
		'(pointerup)': 'pointerUp($event)',
		'(pointercancel)': 'pointerCancel($event)',
	},
	templateUrl: './image-stage.html',
})
export class ImageStage {
	readonly libraryId = input.required<string>();
	readonly image = input<LibraryImage | null>(null);
	readonly previous = input<LibraryImage | null>(null);
	readonly next = input<LibraryImage | null>(null);
	readonly preload = input<readonly LibraryImage[]>([]);
	readonly videoMenu = input(true);
	readonly gestures = input(false);
	readonly hides = input<(image: LibraryImage) => boolean>(() => false);
	readonly stepped = output<LibraryImage>();
	readonly tapped = output<void>();

	private readonly service = inject(ImagesService);
	private readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;

	protected readonly view = signal<View>(FIT);
	protected readonly dragging = signal(false);
	protected readonly offset = signal(0);
	protected readonly springing = signal(false);
	protected readonly zoomable = computed(() => this.image()?.mediaType !== 'video');
	protected readonly transform = computed(() => {
		const view = this.view();
		return `translate(${view.x}px, ${view.y}px) scale(${view.scale})`;
	});
	protected readonly swipeTranslate = computed(() => (this.offset() === 0 ? null : `${this.offset()}px 0`));

	private readonly imageId = computed(() => this.image()?.id);
	private readonly shown = computed(() => [this.image()?.id, this.previous()?.id, this.next()?.id].join(' '));
	private readonly neighbours = computed<Neighbours>(() => ({ previous: !!this.previous(), next: !!this.next() }));
	private sliding = false;
	private slideTimer: ReturnType<typeof setTimeout> | undefined;
	private lastPointer: Point | null = null;
	private readonly pointers = new Map<number, Point>();
	private gesture: Gesture = 'none';
	private gestureStart: Point = CENTRE;
	private lastTap: { at: Point; time: number } | null = null;
	private tapTimer: ReturnType<typeof setTimeout> | undefined;

	constructor() {
		effect(() => {
			this.imageId();
			this.view.set(FIT);
		});
		effect(() => {
			this.shown();
			untracked(() => {
				clearTimeout(this.slideTimer);
				this.sliding = false;
				this.springing.set(false);
				this.offset.set(0);
			});
		});
		effect(() => {
			for (const neighbour of [this.next(), this.previous(), ...this.preload()]) {
				if (neighbour && neighbour.mediaType !== 'video') new Image().src = this.original(neighbour);
			}
		});
		inject(DestroyRef).onDestroy(() => {
			clearTimeout(this.tapTimer);
			clearTimeout(this.slideTimer);
		});
	}

	zoom(zoom: Zoom): void {
		if (zoom === 'fit') {
			this.view.set(FIT);
		} else if (this.zoomable()) {
			this.view.update((view) => zoomedAt(view, zoom === 'in' ? ZOOM_STEP : 1 / ZOOM_STEP, CENTRE));
		}
	}

	protected original(image: LibraryImage): string {
		return this.service.original(this.libraryId(), image.sha256);
	}

	protected thumbnail(image: LibraryImage): string {
		return this.service.thumbnail(this.libraryId(), image.sha256);
	}

	protected wheel(event: WheelEvent): void {
		if (!this.zoomable() || !this.image()) return;
		event.preventDefault();
		this.view.update((view) => zoomedAt(view, Math.exp(-event.deltaY / 500), this.fromCentre(pointOf(event))));
	}

	protected pointerDown(event: PointerEvent): void {
		const target = event.target as HTMLElement;
		if (event.button !== 0 || target.closest('button')) return;
		if (this.gestures()) {
			if (!target.closest('video')) this.gestureDown(event);
			return;
		}
		if (this.view().scale === 1) return;
		event.preventDefault();
		this.host.setPointerCapture(event.pointerId);
		this.lastPointer = pointOf(event);
		this.dragging.set(true);
	}

	protected pointerMove(event: PointerEvent): void {
		if (this.pointers.has(event.pointerId)) {
			this.gestureMove(event);
			return;
		}
		const last = this.lastPointer;
		if (!last) return;
		this.lastPointer = pointOf(event);
		this.view.update((view) => panned(view, { x: event.clientX - last.x, y: event.clientY - last.y }));
	}

	protected pointerUp(event: PointerEvent): void {
		if (this.pointers.has(event.pointerId)) {
			this.gestureUp(event, false);
			return;
		}
		this.lastPointer = null;
		this.dragging.set(false);
	}

	protected pointerCancel(event: PointerEvent): void {
		if (this.pointers.has(event.pointerId)) {
			this.gestureUp(event, true);
			return;
		}
		this.lastPointer = null;
		this.dragging.set(false);
	}

	private gestureDown(event: PointerEvent): void {
		event.preventDefault();
		if (this.sliding) return;
		this.host.setPointerCapture(event.pointerId);
		this.pointers.set(event.pointerId, pointOf(event));
		this.springing.set(false);
		if (this.pointers.size === 1) {
			this.gesture = 'tap';
			this.gestureStart = pointOf(event);
		} else {
			this.springBack();
			this.lastTap = null;
			clearTimeout(this.tapTimer);
			this.gesture = this.pointers.size === 2 && this.zoomable() && this.image() ? 'pinch' : 'none';
		}
	}

	private gestureMove(event: PointerEvent): void {
		const now = pointOf(event);
		if (this.gesture === 'pinch') {
			const before = this.touching();
			this.pointers.set(event.pointerId, now);
			const after = this.touching();
			if (before && after) this.view.update((view) => pinched(view, before, after));
			return;
		}
		const last = this.pointers.get(event.pointerId) ?? now;
		this.pointers.set(event.pointerId, now);
		if (this.pointers.size !== 1) return;
		const start = this.gestureStart;
		if (this.gesture === 'tap') {
			if (Math.hypot(now.x - start.x, now.y - start.y) < SWIPE_SLOP) return;
			this.gesture = this.view().scale > 1 ? 'pan' : 'swipe';
			this.dragging.set(this.gesture === 'pan');
		}
		if (this.gesture === 'pan') {
			this.view.update((view) => panned(view, { x: now.x - last.x, y: now.y - last.y }));
		} else if (this.gesture === 'swipe') {
			this.offset.set(dragged(now.x - start.x, this.neighbours()));
		}
	}

	private gestureUp(event: PointerEvent, cancelled: boolean): void {
		this.pointers.delete(event.pointerId);
		if (this.pointers.size > 0) {
			if (this.gesture === 'pinch') this.gesture = this.view().scale > 1 ? 'pan' : 'none';
			const [remaining] = this.pointers.values();
			this.gestureStart = remaining;
			return;
		}
		const gesture = this.gesture;
		this.gesture = 'none';
		this.dragging.set(false);
		if (gesture === 'swipe' && !cancelled) {
			this.release();
		} else if (gesture === 'swipe') {
			this.springBack();
		} else if (gesture === 'tap' && !cancelled) {
			this.tapAt(pointOf(event), event.timeStamp);
		}
	}

	private release(): void {
		const swipe = swiped(this.offset(), this.host.clientWidth, this.neighbours(), this.view());
		if (!swipe || !this.slideTo(swipe)) this.springBack();
	}

	private slideTo(swipe: Swipe): boolean {
		const to = swipe === 'next' ? this.next() : this.previous();
		if (!to) return false;
		const slide = this.host.clientWidth + SLIDE_GAP;
		this.sliding = true;
		this.springing.set(true);
		this.offset.set(swipe === 'next' ? -slide : slide);
		this.slideTimer = setTimeout(() => this.stepped.emit(to), SLIDE_MS);
		return true;
	}

	private springBack(): void {
		if (this.offset() === 0) return;
		this.springing.set(true);
		this.offset.set(0);
	}

	private tapAt(at: Point, time: number): void {
		const area = this.host.getBoundingClientRect();
		const edge = tappedEdge(at.x - area.left, area.width);
		if (!edge) {
			this.tap(at, time);
			return;
		}
		this.lastTap = null;
		clearTimeout(this.tapTimer);
		this.slideTo(edge);
	}

	private tap(at: Point, time: number): void {
		const last = this.lastTap;
		clearTimeout(this.tapTimer);
		if (last && time - last.time < DOUBLE_TAP_MS && Math.hypot(at.x - last.at.x, at.y - last.at.y) < DOUBLE_TAP_DISTANCE) {
			this.lastTap = null;
			if (this.zoomable() && this.image()) {
				this.view.update((view) => (view.scale > 1 ? FIT : zoomedAt(view, TAP_ZOOM, this.fromCentre(at))));
			}
			return;
		}
		this.lastTap = { at, time };
		this.tapTimer = setTimeout(() => {
			this.lastTap = null;
			this.tapped.emit();
		}, DOUBLE_TAP_MS);
	}

	private touching(): Pair | null {
		if (this.pointers.size !== 2) return null;
		const [a, b] = [...this.pointers.values()].map((point) => this.fromCentre(point));
		return [a, b];
	}

	private fromCentre(point: Point): Point {
		const area = this.host.getBoundingClientRect();
		return { x: point.x - area.left - area.width / 2, y: point.y - area.top - area.height / 2 };
	}
}
