import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, DestroyRef, effect, ElementRef, inject, input, output, signal, untracked } from '@angular/core';
import { LibraryImage } from '@app/models/library-image';
import { ImagesService } from '@app/services/images.service';
import { Zoom } from '@app/shared/keys';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideChevronLeft, lucideChevronRight } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { DOUBLE_TAP_MS, Neighbours, Swipe, TouchAction, TouchGestures } from './gestures';
import { FIT, panned, Point, View, zoomedAt } from './zoom';

const ZOOM_STEP = 1.25;
const CENTRE: Point = { x: 0, y: 0 };
const SLIDE_MS = 200;
const SLIDE_GAP = 16;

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
		'[class.cursor-grab]': 'view().scale > 1 && !dragging() && !controlsHidden()',
		'[class.cursor-grabbing]': 'dragging() && !controlsHidden()',
		'[class.cursor-none]': 'controlsHidden()',
		'(wheel)': 'wheel($event)',
		'(pointerdown)': 'pointerDown($event)',
		'(pointermove)': 'pointerMove($event)',
		'(pointerup)': 'pointerUp($event)',
		'(pointercancel)': 'pointerUp($event, true)',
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
	readonly controlsHidden = input(false);
	readonly panelOver = input(false);
	readonly stepped = output<LibraryImage>();
	readonly tapped = output<void>();
	readonly failed = output<LibraryImage>();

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
	private readonly touches = new TouchGestures(() => ({
		view: this.view(),
		width: this.host.clientWidth,
		neighbours: this.neighbours(),
		zoomable: this.zoomable() && !!this.image(),
	}));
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
			if (!target.closest('video')) this.touchDown(event);
			return;
		}
		if (this.view().scale === 1) return;
		event.preventDefault();
		this.host.setPointerCapture(event.pointerId);
		this.lastPointer = pointOf(event);
		this.dragging.set(true);
	}

	protected pointerMove(event: PointerEvent): void {
		if (this.touches.tracks(event.pointerId)) {
			this.apply(this.touches.move(event.pointerId, this.fromCentre(pointOf(event))));
			return;
		}
		const last = this.lastPointer;
		if (!last) return;
		this.lastPointer = pointOf(event);
		this.view.update((view) => panned(view, { x: event.clientX - last.x, y: event.clientY - last.y }));
	}

	protected pointerUp(event: PointerEvent, cancelled = false): void {
		if (this.touches.tracks(event.pointerId)) {
			this.apply(this.touches.up(event.pointerId, this.fromCentre(pointOf(event)), event.timeStamp, cancelled));
			return;
		}
		this.lastPointer = null;
		this.dragging.set(false);
	}

	private touchDown(event: PointerEvent): void {
		event.preventDefault();
		if (this.sliding) return;
		this.host.setPointerCapture(event.pointerId);
		this.springing.set(false);
		this.apply(this.touches.down(event.pointerId, this.fromCentre(pointOf(event))));
	}

	private apply(action: TouchAction): void {
		this.dragging.set(this.touches.panning);
		switch (action.kind) {
			case 'view':
				this.view.set(action.view);
				return;
			case 'offset':
				this.offset.set(action.offset);
				return;
			case 'springBack':
				this.springBack();
				return;
			case 'cancel':
				clearTimeout(this.tapTimer);
				this.springBack();
				return;
			case 'step':
				clearTimeout(this.tapTimer);
				if (!this.slideTo(action.to)) this.springBack();
				return;
			case 'zoom':
				clearTimeout(this.tapTimer);
				this.view.set(action.view);
				return;
			case 'tap':
				clearTimeout(this.tapTimer);
				this.tapTimer = setTimeout(() => this.tapped.emit(), DOUBLE_TAP_MS);
				return;
			case 'none':
				return;
		}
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

	private fromCentre(point: Point): Point {
		const area = this.host.getBoundingClientRect();
		return { x: point.x - area.left - area.width / 2, y: point.y - area.top - area.height / 2 };
	}
}
