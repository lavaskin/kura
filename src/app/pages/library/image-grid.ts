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
import { LibraryImage } from '@app/models/library-image';
import { CLOSE_GOES_BACK } from '@app/pages/image/viewer-state';
import { ImagesService } from '@app/services/images.service';
import { BrowseQuery, browseQueryKey } from '@app/shared/browse-query';
import { CountPipe } from '@app/shared/count-pipe';
import { DurationPipe } from '@app/shared/duration-pipe';
import { onShortcut } from '@app/shared/shortcuts';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArchive, lucideArrowUp, lucideCheck, lucideFilm, lucideHistory, lucideImages, lucidePlay, lucideSearchX } from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';
import { ImageList } from './image-list';
import { THUMBNAIL_PIXELS, ThumbnailSizes } from './thumbnail-size';

const GAP = 8;
const PLACEHOLDER_ROWS = 2;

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
		HlmBadgeImports,
		HlmButtonImports,
		HlmSkeletonImports,
		HlmTooltipImports,
	],
	providers: [provideIcons({ lucideArchive, lucideArrowUp, lucideCheck, lucideFilm, lucideHistory, lucideImages, lucidePlay, lucideSearchX })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'relative flex min-h-0 flex-1 flex-col' },
	templateUrl: './image-grid.html',
})
export class ImageGrid {
	protected readonly list = inject(ImageList);
	private readonly service = inject(ImagesService);
	private readonly sizes = inject(ThumbnailSizes);
	private readonly document = inject(DOCUMENT);
	private readonly injector = inject(Injector);
	private readonly viewport = viewChild(CdkVirtualScrollViewport);

	private readonly width = signal(0);
	private readonly height = signal(0);
	private readonly offset = signal(0);
	private readonly renderedRange = signal<ListRange | null>(null);
	private readonly focusing = signal<number | null>(null);

	protected readonly closeGoesBack = CLOSE_GOES_BACK;

	protected readonly placeholders = Array.from({ length: 30 }, (_, i) => i);
	protected readonly columns = computed(() =>
		Math.max(1, Math.floor((this.width() + GAP) / (THUMBNAIL_PIXELS[this.sizes.size()] + GAP))),
	);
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
	protected readonly newerCount = computed(() => this.list.newer().length);
	protected readonly newerWaiting = computed(() => this.newerCount() > 0 || this.list.newerMore());
	protected readonly filtered = computed(() => {
		const query = this.list.query();
		return this.filtering(query) || query.search !== '' || (query.safe && (this.list.library()?.imageCount ?? 0) > 0);
	});
	protected readonly nothingMatches = computed(() => {
		const query = this.list.query();
		const filters = this.filtering(query);
		const searched = query.search !== '';
		if (!filters && !searched) {
			return "Safe mode hides this library's questionable and explicit images, and it has no others yet. Turn it off in the top bar to see them.";
		}
		const chosen = !searched ? 'the filters you chose' : filters ? 'the search and filters you chose' : 'the search';
		const change = `Change ${searched && !filters ? 'it' : 'them'} to see others`;
		return query.safe
			? `None of this library's images match ${chosen}. ${change}, or turn off safe mode, which hides questionable and explicit images.`
			: `None of this library's images match ${chosen}. ${change}.`;
	});

	constructor() {
		effect((onCleanup) => {
			const viewport = this.viewport();
			if (!viewport) return;
			const element = viewport.elementRef.nativeElement;
			const measure = (): void => {
				this.width.set(element.clientWidth);
				this.height.set(element.clientHeight);
				this.offset.set(element.scrollTop);
			};
			const observer = new ResizeObserver(measure);
			observer.observe(element);
			const scrolled = viewport.elementScrolled().subscribe(() => this.offset.set(element.scrollTop));
			const rendered = viewport.renderedRangeStream.subscribe((range) => this.renderedRange.set(range));
			measure();
			onCleanup(() => {
				observer.disconnect();
				scrolled.unsubscribe();
				rendered.unsubscribe();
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
			if (this.list.importedWaiting() && this.atTop() && !this.list.viewerOpen()) untracked(() => void this.list.showImported());
		});
		let shape: { columns: number; rowHeight: number } | null = null;
		effect(() => {
			const next = { columns: this.columns(), rowHeight: this.rowHeight() };
			const viewport = untracked(this.viewport);
			const previous = shape;
			shape = next;
			if (!viewport || !previous || (previous.columns === next.columns && previous.rowHeight === next.rowHeight)) return;
			const first = Math.floor(viewport.measureScrollOffset() / previous.rowHeight) * previous.columns;
			afterNextRender(() => viewport.scrollToOffset(Math.floor(first / next.columns) * next.rowHeight), {
				injector: this.injector,
			});
		});
		effect(() => {
			if (this.list.viewerOpen()) return;
			const viewed = untracked(this.list.lastViewed);
			if (viewed === null) return;
			untracked(() => {
				this.list.lastViewed.set(null);
				if (viewed.query === browseQueryKey(this.list.query())) void this.reveal(viewed.id);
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
		onShortcut((event) => {
			if (this.list.viewerOpen() || !this.list.loaded()) return false;
			if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'a') {
				this.list.selection.selectAll();
				return true;
			}
			if (event.key === 'Escape' && this.list.selection.ids().size > 0) {
				this.list.selection.clear();
				return true;
			}
			if (event.key === 'Delete' && this.list.selectedImages().length > 0) {
				void this.list.deleteSelected();
				return true;
			}
			return false;
		});
	}

	protected readonly trackRow = (_: number, row: GridRow): number => row.index;

	private filtering(query: BrowseQuery): boolean {
		return query.media.length > 0 || query.show !== 'all';
	}

	protected thumbnail(image: LibraryImage): string {
		return this.service.thumbnail(this.list.libraryId() ?? '', image.sha256);
	}

	protected clicked(event: MouseEvent, image: LibraryImage): void {
		if (event.ctrlKey || event.metaKey) {
			event.preventDefault();
			this.list.selection.toggle(image.id);
		} else if (event.shiftKey) {
			event.preventDefault();
			this.list.selection.extendTo(image.id);
		}
	}

	protected async showNewer(): Promise<void> {
		await this.list.showNewer();
		this.viewport()?.scrollToOffset(0);
	}

	private async reveal(id: number): Promise<void> {
		const loaded = this.list.images().length;
		if (!(await this.list.loadThrough(id)) || this.list.viewerOpen()) return;
		if (this.list.images().length !== loaded) await this.rendered();
		const viewport = this.viewport();
		const index = this.list.images().findIndex((image) => image.id === id);
		if (!viewport || index < 0) return;
		const rowHeight = this.rowHeight();
		const top = Math.floor(index / this.columns()) * rowHeight;
		const offset = viewport.measureScrollOffset();
		const height = this.height();
		if (top < offset || top + rowHeight > offset + height) {
			viewport.scrollToOffset(Math.max(0, top - (height - rowHeight) / 2));
		}
		this.focusing.set(id);
	}

	private rendered(): Promise<void> {
		return new Promise((resolve) => afterNextRender(() => resolve(), { injector: this.injector }));
	}
}
