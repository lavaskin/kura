import { A11yModule } from '@angular/cdk/a11y';
import { Location } from '@angular/common';
import {
	afterNextRender,
	ChangeDetectionStrategy,
	Component,
	computed,
	effect,
	ElementRef,
	inject,
	input,
	numberAttribute,
	signal,
	untracked,
} from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { injectDeleteImages } from '@app/components/delete-images-dialog/delete-images-dialog';
import { LoadError } from '@app/components/load-error/load-error';
import { ImageDetails, ImageFile, LibraryImage } from '@app/models/library-image';
import { ImageList } from '@app/pages/library/image-list';
import { ImagesService } from '@app/services/images.service';
import { apiErrorMessage } from '@app/shared/api';
import { browseQueryFrom, browseQueryKey, BrowseQuery } from '@app/shared/browse-query';
import { onShortcut } from '@app/shared/shortcuts';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
	lucideArchive,
	lucideArrowLeft,
	lucideChevronLeft,
	lucideChevronRight,
	lucideFolderOpen,
	lucideInbox,
	lucideInfo,
	lucideTrash2,
} from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { ImageInfo } from './image-info';
import { FIT, panned, Point, View, zoomedAt } from './zoom';

const INFO_KEY = 'kura.viewerInfo';
const ZOOM_STEP = 1.25;
const CENTRE: Point = { x: 0, y: 0 };

interface ViewerState {
	fromGrid?: boolean;
}

@Component({
	selector: 'kura-image-page',
	imports: [A11yModule, NgIcon, LoadError, ImageInfo, HlmButtonImports, HlmSkeletonImports],
	providers: [
		provideIcons({
			lucideArchive,
			lucideArrowLeft,
			lucideChevronLeft,
			lucideChevronRight,
			lucideFolderOpen,
			lucideInbox,
			lucideInfo,
			lucideTrash2,
		}),
	],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: {
		class: 'fixed inset-0 z-40 flex flex-col bg-background outline-none',
		role: 'dialog',
		'aria-modal': 'true',
		'aria-labelledby': 'viewer-title',
		tabindex: '-1',
	},
	templateUrl: './image.page.html',
})
export class ImagePage {
	readonly id = input.required<string>();
	readonly imageId = input.required<number, unknown>({ transform: numberAttribute });

	private readonly service = inject(ImagesService);
	private readonly list = inject(ImageList);
	private readonly router = inject(Router);
	private readonly location = inject(Location);
	private readonly deleteImages = injectDeleteImages();
	private readonly queryParams = toSignal(inject(ActivatedRoute).queryParamMap, { requireSync: true });
	private readonly query = computed(() => browseQueryFrom(this.queryParams()), {
		equal: (a, b) => browseQueryKey(a) === browseQueryKey(b),
	});

	protected readonly details = signal<ImageDetails | null>(null);
	protected readonly error = signal<unknown>(null);
	protected readonly actionError = signal<string | null>(null);
	protected readonly acting = signal(false);
	protected readonly showInfo = signal(localStorage.getItem(INFO_KEY) !== 'hidden');
	protected readonly view = signal<View>(FIT);
	protected readonly dragging = signal(false);
	protected readonly image = computed(() => this.details()?.image ?? null);
	protected readonly zoomable = computed(() => this.image()?.mediaType !== 'video');
	protected readonly transform = computed(() => {
		const view = this.view();
		return `translate(${view.x}px, ${view.y}px) scale(${view.scale})`;
	});
	protected readonly firstFile = computed(() => this.details()?.files.find((file) => !file.missing) ?? null);

	private generation = 0;
	private lastPointer: Point | null = null;

	constructor() {
		const host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
		afterNextRender(() => host.focus());
		effect(() => {
			const id = this.id();
			const imageId = this.imageId();
			const query = this.query();
			untracked(() => void this.load(id, imageId, query));
		});
		effect(() => localStorage.setItem(INFO_KEY, this.showInfo() ? 'shown' : 'hidden'));
		onShortcut((event) => (event.ctrlKey || event.metaKey || event.altKey ? false : this.shortcut(event.key)));
	}

	protected original(image: LibraryImage): string {
		return this.service.original(this.id(), image.sha256);
	}

	protected reload(): void {
		void this.load(this.id(), this.imageId(), this.query());
	}

	protected close(): void {
		if ((this.location.getState() as ViewerState | null)?.fromGrid) {
			this.location.back();
		} else {
			void this.router.navigate(['/libraries', this.id()], { queryParamsHandling: 'preserve' });
		}
	}

	protected step(to: LibraryImage | null | undefined): void {
		if (!to) return;
		void this.router.navigate(['/libraries', this.id(), 'images', to.id], {
			queryParamsHandling: 'preserve',
			replaceUrl: true,
			state: { fromGrid: (this.location.getState() as ViewerState | null)?.fromGrid ?? false },
		});
	}

	protected async toggleArchived(): Promise<void> {
		const image = this.image();
		if (!image || this.acting()) return;
		const archived = !image.archived;
		this.acting.set(true);
		this.actionError.set(null);
		try {
			await this.list.archive([image.id], archived);
			this.details.update((details) =>
				details?.image.id === image.id ? { ...details, image: { ...details.image, archived } } : details,
			);
		} catch (error) {
			this.actionError.set(apiErrorMessage(error));
		} finally {
			this.acting.set(false);
		}
	}

	protected async delete(): Promise<void> {
		const details = this.details();
		if (!details) return;
		this.actionError.set(null);
		const result = await this.deleteImages(this.id(), [details.image]);
		if (result === undefined) return;
		if ('error' in result) {
			this.actionError.set(result.error);
			void this.list.reload();
			this.reload();
			return;
		}
		this.list.removed([details.image.id]);
		const to = details.next ?? details.previous;
		if (to) {
			this.step(to);
		} else {
			this.close();
		}
	}

	protected async showInFolder(file: ImageFile | null): Promise<void> {
		if (!file) return;
		this.actionError.set(null);
		try {
			await this.service.showInFolder(this.id(), file.id);
		} catch (error) {
			this.actionError.set(apiErrorMessage(error));
		}
	}

	protected wheel(event: WheelEvent): void {
		if (!this.zoomable()) return;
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

	private async load(id: string, imageId: number, query: BrowseQuery): Promise<void> {
		const generation = ++this.generation;
		this.error.set(null);
		this.actionError.set(null);
		try {
			const details = await this.service.details(id, imageId, query);
			if (generation !== this.generation) return;
			this.view.set(FIT);
			this.details.set(details);
			this.list.lastViewed.set(details.image.id);
			for (const neighbour of [details.next, details.previous]) {
				if (neighbour && neighbour.mediaType !== 'video') new Image().src = this.original(neighbour);
			}
		} catch (error) {
			if (generation !== this.generation) return;
			this.details.set(null);
			this.error.set(error);
		}
	}

	private shortcut(key: string): boolean {
		const details = this.details();
		switch (key) {
			case 'ArrowLeft':
				this.step(details?.previous);
				return true;
			case 'ArrowRight':
				this.step(details?.next);
				return true;
			case 'Escape':
				this.close();
				return true;
			case '+':
			case '=':
				if (this.zoomable()) this.view.update((view) => zoomedAt(view, ZOOM_STEP, CENTRE));
				return true;
			case '-':
				if (this.zoomable()) this.view.update((view) => zoomedAt(view, 1 / ZOOM_STEP, CENTRE));
				return true;
			case '0':
				this.view.set(FIT);
				return true;
			case 'a':
				void this.toggleArchived();
				return true;
			case 'i':
				this.showInfo.update((shown) => !shown);
				return true;
			case 'Delete':
				void this.delete();
				return true;
			default:
				return false;
		}
	}
}
