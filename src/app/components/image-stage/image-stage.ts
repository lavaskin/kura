import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { LibraryImage } from '@app/models/library-image';
import { ImagesService } from '@app/services/images.service';
import { Zoom } from '@app/shared/keys';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideChevronLeft, lucideChevronRight } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { FIT, panned, Point, View, zoomedAt } from './zoom';

const ZOOM_STEP = 1.25;
const CENTRE: Point = { x: 0, y: 0 };

@Component({
	selector: 'kura-image-stage',
	imports: [NgIcon, HlmButtonImports],
	providers: [provideIcons({ lucideChevronLeft, lucideChevronRight })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: {
		class: 'relative flex min-w-0 flex-1 touch-none flex-col overflow-hidden',
		'[class.cursor-grab]': 'view().scale > 1 && !dragging()',
		'[class.cursor-grabbing]': 'dragging()',
		'(wheel)': 'wheel($event)',
		'(pointerdown)': 'pointerDown($event)',
		'(pointermove)': 'pointerMove($event)',
		'(pointerup)': 'pointerUp()',
		'(pointercancel)': 'pointerUp()',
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
	readonly stepped = output<LibraryImage>();

	private readonly service = inject(ImagesService);

	protected readonly view = signal<View>(FIT);
	protected readonly dragging = signal(false);
	protected readonly zoomable = computed(() => this.image()?.mediaType !== 'video');
	protected readonly transform = computed(() => {
		const view = this.view();
		return `translate(${view.x}px, ${view.y}px) scale(${view.scale})`;
	});

	private readonly imageId = computed(() => this.image()?.id);
	private lastPointer: Point | null = null;

	constructor() {
		effect(() => {
			this.imageId();
			this.view.set(FIT);
		});
		effect(() => {
			for (const neighbour of [this.next(), this.previous(), ...this.preload()]) {
				if (neighbour && neighbour.mediaType !== 'video') new Image().src = this.original(neighbour);
			}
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

	protected wheel(event: WheelEvent): void {
		if (!this.zoomable() || !this.image()) return;
		event.preventDefault();
		const area = (event.currentTarget as HTMLElement).getBoundingClientRect();
		const point = { x: event.clientX - area.left - area.width / 2, y: event.clientY - area.top - area.height / 2 };
		this.view.update((view) => zoomedAt(view, Math.exp(-event.deltaY / 500), point));
	}

	protected pointerDown(event: PointerEvent): void {
		if (event.button !== 0 || this.view().scale === 1 || (event.target as HTMLElement).closest('button')) return;
		event.preventDefault();
		(event.currentTarget as HTMLElement).setPointerCapture(event.pointerId);
		this.lastPointer = { x: event.clientX, y: event.clientY };
		this.dragging.set(true);
	}

	protected pointerMove(event: PointerEvent): void {
		const last = this.lastPointer;
		if (!last) return;
		this.lastPointer = { x: event.clientX, y: event.clientY };
		this.view.update((view) => panned(view, { x: event.clientX - last.x, y: event.clientY - last.y }));
	}

	protected pointerUp(): void {
		this.lastPointer = null;
		this.dragging.set(false);
	}
}
