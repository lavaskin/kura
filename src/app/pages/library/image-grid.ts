import { ListRange } from '@angular/cdk/collections';
import { CdkVirtualScrollViewport, ScrollingModule } from '@angular/cdk/scrolling';
import { DOCUMENT } from '@angular/common';
import {
	afterNextRender,
	afterRenderEffect,
	ChangeDetectionStrategy,
	Component,
	computed,
	effect,
	inject,
	Injector,
	signal,
	untracked,
	viewChild,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { LoadError } from '@app/components/load-error/load-error';
import { SetBadge } from '@app/components/set-badge/set-badge';
import { LibraryImage } from '@app/models/library-image';
import { ImagesService } from '@app/services/images.service';
import { SessionService } from '@app/services/session.service';
import { CLOSE_GOES_BACK } from '@app/shared/back-to-grid';
import { BrowseQuery, browseQueryKey } from '@app/shared/browse-query';
import { CountPipe } from '@app/shared/count-pipe';
import { DurationPipe } from '@app/shared/duration-pipe';
import { repeatDropped } from '@app/shared/keys';
import { PhoneWidth } from '@app/shared/phone-width';
import { onShortcut } from '@app/shared/shortcuts';
import { tileIds } from '@app/shared/tiles';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
	lucideArchive,
	lucideArrowUp,
	lucideCheck,
	lucideFilm,
	lucideHistory,
	lucideImages,
	lucideInbox,
	lucidePlay,
	lucideSearchX,
} from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';
import { Box, boxBetween, tilesInBox } from './box-selection';
import { GridEdits } from './grid-edits';
import { GridAction, gridAction } from './grid-keys';
import { ImageList } from './image-list';
import { PHONE_COLUMNS, THUMBNAIL_PIXELS, ThumbnailSizes } from './thumbnail-size';

const GAP = 8;
const PLACEHOLDER_ROWS = 2;
const DRAG_START = 6;
const SCROLL_EDGE = 40;
const PRIMARY_BUTTON = 1;

interface Drag {
	pointerId: number;
	x: number;
	y: number;
	clientX: number;
	clientY: number;
	adding: boolean;
	base: ReadonlySet<number> | null;
}

interface GridRow {
	index: number;
	images: LibraryImage[];
	placeholders: number[];
}

@Component({
	selector: 'kura-image-grid',
	imports: [
		ScrollingModule,
		RouterLink,
		NgIcon,
		CountPipe,
		DurationPipe,
		EmptyState,
		LoadError,
		SetBadge,
		HlmBadgeImports,
		HlmButtonImports,
		HlmSkeletonImports,
		HlmTooltipImports,
	],
	providers: [
		provideIcons({ lucideArchive, lucideArrowUp, lucideCheck, lucideFilm, lucideHistory, lucideImages, lucideInbox, lucidePlay, lucideSearchX }),
	],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: {
		class: 'relative flex min-h-0 flex-1 flex-col max-md:flex-none',
		'(window:pointerup)': 'pointerup($event)',
		'(window:pointercancel)': 'pointercancel($event)',
	},
	templateUrl: './image-grid.html',
})
export class ImageGrid {
	protected readonly list = inject(ImageList);
	private readonly edits = inject(GridEdits);
	private readonly service = inject(ImagesService);
	protected readonly thisPc = inject(SessionService).thisPc;
	private readonly sizes = inject(ThumbnailSizes);
	private readonly phoneWidth = inject(PhoneWidth);
	protected readonly phone = this.phoneWidth.phone;
	protected readonly buttonSize = this.phoneWidth.buttonSize;
	private readonly document = inject(DOCUMENT);
	private readonly injector = inject(Injector);
	private readonly viewport = viewChild(CdkVirtualScrollViewport);

	private readonly width = signal(0);
	private readonly height = signal(0);
	private readonly offset = signal(0);
	private readonly renderedRange = signal<ListRange | null>(null);
	private readonly focusing = signal<number | null>(null);
	protected readonly box = signal<Box | null>(null);
	private drag: Drag | null = null;
	private scrollFrame = 0;
	private swallowClick = false;

	protected readonly closeGoesBack = CLOSE_GOES_BACK;

	protected readonly placeholders = Array.from({ length: 30 }, (_, i) => i);
	protected readonly columns = computed(() => {
		if (this.phone()) return PHONE_COLUMNS[this.sizes.phoneSize()][this.phoneWidth.widePhone() ? 'wide' : 'narrow'];
		return Math.max(1, Math.floor((this.width() + GAP) / (THUMBNAIL_PIXELS[this.sizes.size()] + GAP)));
	});
	protected readonly rowHeight = computed(() =>
		this.width() > 0 ? (this.width() - GAP * (this.columns() - 1)) / this.columns() + GAP : THUMBNAIL_PIXELS[this.sizes.size()] + GAP,
	);
	protected readonly columnTemplate = computed(() => `repeat(${this.columns()}, minmax(0, 1fr))`);
	protected readonly rows = computed(() => {
		const images = this.list.images();
		const columns = this.columns();
		const rows: GridRow[] = [];
		for (let start = 0; start < images.length; start += columns) {
			rows.push({ index: rows.length, images: images.slice(start, start + columns), placeholders: [] });
		}
		if (this.list.loadingMore()) {
			const placeholders = Array.from({ length: columns }, (_, i) => i);
			for (let i = 0; i < PLACEHOLDER_ROWS; i++) rows.push({ index: rows.length, images: [], placeholders });
		}
		return rows;
	});
	protected readonly atTop = computed(() => this.offset() < this.rowHeight() / 2);
	readonly scrolledDown = computed(() => !this.atTop());
	protected readonly newerCount = computed(() => this.list.newer().length);
	protected readonly newerWaiting = computed(() => this.newerCount() > 0 || this.list.newerMore());
	protected readonly filtered = computed(() => {
		const query = this.list.query();
		return this.filtering(query) || query.search !== '' || (query.safe && (this.list.library()?.imageCount ?? 0) > 0);
	});
	protected readonly inboxOnly = computed(() => {
		const query = this.list.query();
		return query.show === 'inbox' && query.media.length === 0 && query.search === '' && (this.list.library()?.imageCount ?? 0) > 0;
	});
	protected readonly emptyInbox = computed(() =>
		this.list.query().safe
			? {
					title: 'No images shown',
					description: 'Safe mode shows only general and sensitive images, and none are in the inbox. Turn it off in the top bar to see the rest.',
				}
			: {
					title: 'The inbox is empty',
					description: this.thisPc()
						? "New files wait here until they're archived. Add them with Add files, or by dropping them on this page."
						: "New files wait here until they're archived on the PC kura runs on.",
				},
	);
	protected readonly nothingMatches = computed(() => {
		const query = this.list.query();
		const filters = this.filtering(query);
		const searched = query.search !== '';
		if (!filters && !searched) {
			return "Safe mode shows only general and sensitive images, and none of this library's are rated either yet. Turn it off in the top bar to see them.";
		}
		const chosen = !searched ? 'the filters you chose' : filters ? 'the search and filters you chose' : 'the search';
		const change = `Change ${searched && !filters ? 'it' : 'them'} to see others`;
		return query.safe
			? `None of this library's images match ${chosen}. ${change}, or turn off safe mode, which shows only general and sensitive images.`
			: `None of this library's images match ${chosen}. ${change}.`;
	});

	constructor() {
		effect((onCleanup) => {
			const viewport = this.viewport();
			if (!viewport) return;
			const element = viewport.elementRef.nativeElement;
			const scroller = viewport.scrollable.getElementRef().nativeElement;
			const measure = (): void => {
				this.width.set(element.clientWidth);
				this.height.set(scroller.clientHeight);
				this.offset.set(viewport.measureScrollOffset());
			};
			const observer = new ResizeObserver(measure);
			observer.observe(element);
			if (scroller !== element) observer.observe(scroller);
			const scrolled = viewport.scrollable.elementScrolled().subscribe(() => {
				this.offset.set(viewport.measureScrollOffset());
				if (this.drag?.base) this.boxSelect();
			});
			const rendered = viewport.renderedRangeStream.subscribe((range) => this.renderedRange.set(range));
			const swallow = (event: MouseEvent): void => {
				if (!this.swallowClick) return;
				this.swallowClick = false;
				event.preventDefault();
				event.stopPropagation();
			};
			element.addEventListener('click', swallow, true);
			measure();
			onCleanup(() => {
				observer.disconnect();
				scrolled.unsubscribe();
				rendered.unsubscribe();
				element.removeEventListener('click', swallow, true);
				this.endDrag();
			});
		});
		effect(() => {
			const height = this.height();
			const rowHeight = this.rowHeight();
			const lastShown = (this.offset() + height) / rowHeight;
			if (height > 0 && this.list.more() && lastShown + (2 * height) / rowHeight >= this.rows().length) {
				untracked(() => void this.list.loadMore());
			}
		});
		effect(() => {
			if (this.newerWaiting() && this.atTop() && !this.list.viewerOpen()) untracked(() => void this.list.showNewer());
		});
		effect(() => {
			if (this.list.importedWaiting() && this.atTop() && !this.list.viewerOpen()) untracked(() => void this.list.refresh());
		});
		let shape: { columns: number; rowHeight: number } | null = null;
		effect(() => {
			const next = { columns: this.columns(), rowHeight: this.rowHeight() };
			const viewport = untracked(this.viewport);
			const previous = shape;
			shape = next;
			if (!viewport || !previous || (previous.columns === next.columns && previous.rowHeight === next.rowHeight)) return;
			const offset = viewport.measureScrollOffset();
			if (offset === 0) return;
			const first = Math.floor(offset / previous.rowHeight) * previous.columns;
			afterNextRender(() => this.scrollWithin(viewport, Math.floor(first / next.columns) * next.rowHeight), {
				injector: this.injector,
			});
		});
		effect(() => {
			if (this.list.viewerOpen()) return;
			const viewed = untracked(this.list.lastViewed);
			if (viewed === null) return;
			untracked(() => {
				if (viewed.query === browseQueryKey(this.list.query())) void this.reveal(viewed.image.id);
				else this.list.lastViewed.set(null);
			});
		});
		afterRenderEffect(() => {
			this.renderedRange();
			const id = this.focusing();
			const tile = id === null ? null : this.document.getElementById(`image-${id}`);
			if (!tile) return;
			tile.focus({ preventScroll: true });
			this.focusing.set(null);
		});
		onShortcut((event) => this.shortcut(event));
	}

	private shortcut(event: KeyboardEvent): boolean {
		const action = this.list.viewerOpen() || !this.thisPc() || this.phone() ? null : gridAction(event);
		if (!action || !this.applies(action)) return false;
		if (repeatDropped(event, action)) return true;
		switch (action.kind) {
			case 'undo':
				void this.edits.undo();
				return true;
			case 'select':
				this.list.selectLoaded();
				return true;
			case 'clear':
				this.list.clearSelection();
				return true;
			case 'delete':
				void this.edits.delete();
				return true;
		}
	}

	private applies(action: GridAction): boolean {
		if (action.kind === 'undo') return true;
		if (!this.list.loaded()) return false;
		return action.kind === 'select' || this.list.selectedCount() > 0;
	}

	protected readonly trackRow = (_: number, row: GridRow): number => row.index;

	private filtering(query: BrowseQuery): boolean {
		return query.media.length > 0 || query.show !== 'all';
	}

	protected thumbnail(image: LibraryImage): string {
		return this.service.thumbnail(this.list.libraryId() ?? '', image.sha256);
	}

	protected clicked(event: MouseEvent, image: LibraryImage): void {
		if (!this.thisPc() || this.phone()) return;
		if (event.ctrlKey || event.metaKey) {
			event.preventDefault();
			this.list.toggleSelected(image.id);
		} else if (event.shiftKey) {
			event.preventDefault();
			this.list.extendSelection(image.id);
		}
	}

	protected dragOut(event: DragEvent, image: LibraryImage): void {
		const transfer = event.dataTransfer;
		const libraryId = this.list.libraryId();
		if (!transfer || libraryId === null || !this.list.isSelected(image.id)) {
			event.preventDefault();
			return;
		}
		const files = this.list.selectedFrom(image);
		const urls = files.map((file) => new URL(this.service.original(libraryId, file.sha256, file.fileName), this.document.baseURI).href);
		transfer.effectAllowed = 'copy';
		transfer.setData('text/uri-list', urls.join('\r\n'));
		transfer.setData('text/plain', urls.join('\n'));
		if (files.length === 1) transfer.setData('DownloadURL', `application/octet-stream:${files[0].fileName}:${urls[0]}`);
	}

	protected pointerdown(event: PointerEvent): void {
		const element = this.viewport()?.elementRef.nativeElement;
		this.swallowClick = false;
		if (!element || !this.thisPc() || this.phone() || event.pointerType === 'touch' || event.button !== 0 || this.drag || this.onSelectedTile(event)) {
			return;
		}
		const rect = element.getBoundingClientRect();
		if (event.clientX - rect.left >= element.clientWidth) return;
		this.drag = {
			pointerId: event.pointerId,
			x: event.clientX - rect.left,
			y: event.clientY - rect.top + element.scrollTop,
			clientX: event.clientX,
			clientY: event.clientY,
			adding: event.ctrlKey || event.metaKey || event.shiftKey,
			base: null,
		};
	}

	protected pointermove(event: PointerEvent): void {
		const drag = this.drag;
		const element = this.viewport()?.elementRef.nativeElement;
		if (!drag || !element || drag.pointerId !== event.pointerId) return;
		if ((event.buttons & PRIMARY_BUTTON) === 0) {
			this.endDrag();
			return;
		}
		drag.clientX = event.clientX;
		drag.clientY = event.clientY;
		if (drag.base === null) {
			const rect = element.getBoundingClientRect();
			const moved = Math.hypot(event.clientX - rect.left - drag.x, event.clientY - rect.top + element.scrollTop - drag.y);
			if (moved < DRAG_START) return;
			element.setPointerCapture(event.pointerId);
			drag.base = drag.adding ? new Set(this.list.leaveEverything()) : new Set();
			this.list.boxing.set(true);
		}
		this.boxSelect();
		this.scrollNearEdge();
	}

	protected pointerup(event: PointerEvent): void {
		if (this.drag?.pointerId !== event.pointerId) return;
		this.swallowClick = this.drag.base !== null;
		this.endDrag();
	}

	protected pointercancel(event: PointerEvent): void {
		if (this.drag?.pointerId === event.pointerId) this.endDrag();
	}

	private onSelectedTile(event: PointerEvent): boolean {
		const tile = event.target instanceof Element ? event.target.closest<HTMLElement>('a[id^="image-"]') : null;
		return tile !== null && this.list.isSelected(Number(tile.id.slice('image-'.length)));
	}

	protected endDrag(): void {
		this.drag = null;
		this.box.set(null);
		this.list.boxing.set(false);
		cancelAnimationFrame(this.scrollFrame);
		this.scrollFrame = 0;
	}

	private boxSelect(): void {
		const drag = this.drag;
		const element = this.viewport()?.elementRef.nativeElement;
		if (!drag?.base || !element) return;
		const rect = element.getBoundingClientRect();
		const top = element.scrollTop;
		const x = Math.min(Math.max(drag.clientX - rect.left, 0), element.clientWidth);
		const y = Math.min(Math.max(drag.clientY - rect.top, 0), element.clientHeight) + top;
		const box = boxBetween(drag.x, drag.y, x, y);
		const images = this.list.images();
		const boxed = tilesInBox(box, { width: this.width(), columns: this.columns(), rowHeight: this.rowHeight(), gap: GAP, tiles: images.length });
		this.list.select([...drag.base, ...boxed.flatMap((index) => tileIds(images[index]))]);
		this.box.set({
			left: box.left,
			right: box.right,
			top: Math.max(box.top - top, 0),
			bottom: Math.min(box.bottom - top, element.clientHeight),
		});
	}

	private scrollNearEdge(): void {
		cancelAnimationFrame(this.scrollFrame);
		this.scrollFrame = 0;
		const drag = this.drag;
		const element = this.viewport()?.elementRef.nativeElement;
		if (!drag?.base || !element) return;
		const rect = element.getBoundingClientRect();
		const above = rect.top + SCROLL_EDGE - drag.clientY;
		const below = drag.clientY - (rect.bottom - SCROLL_EDGE);
		const speed = above > 0 ? -Math.min(above, 2 * SCROLL_EDGE) / 2 : below > 0 ? Math.min(below, 2 * SCROLL_EDGE) / 2 : 0;
		if (speed === 0) return;
		this.scrollFrame = requestAnimationFrame(() => {
			element.scrollTop += speed;
			this.boxSelect();
			this.scrollNearEdge();
		});
	}

	toTop(): void {
		this.viewport()?.scrollToOffset(0, 'smooth');
		const first = this.list.images()[0];
		if (first) this.focusing.set(first.id);
	}

	protected async showNewer(): Promise<void> {
		await this.list.showNewer();
		this.viewport()?.scrollToOffset(0);
	}

	private async reveal(id: number): Promise<void> {
		const loaded = this.list.images().length;
		const found = await this.list.loadThrough(id);
		if (this.list.viewerOpen() || this.list.lastViewed()?.image.id !== id) return;
		this.list.lastViewed.set(null);
		if (!found) return;
		if (this.list.images().length !== loaded) await this.rendered();
		const viewport = this.viewport();
		const tile = this.list.tileFor(id);
		const index = tile ? this.list.images().indexOf(tile) : -1;
		if (!viewport || !tile || index < 0) return;
		const rowHeight = this.rowHeight();
		const top = Math.floor(index / this.columns()) * rowHeight;
		const offset = viewport.measureScrollOffset();
		const height = this.height();
		if (top < offset || top + rowHeight > offset + height) this.scrollWithin(viewport, Math.max(0, top - (height - rowHeight) / 2));
		this.focusing.set(tile.id);
	}

	private scrollWithin(viewport: CdkVirtualScrollViewport, top: number): void {
		const start = viewport.scrollable === viewport ? 0 : viewport.measureViewportOffset();
		viewport.scrollToOffset(start + top);
	}

	private rendered(): Promise<void> {
		return new Promise((resolve) => afterNextRender(() => resolve(), { injector: this.injector }));
	}
}
