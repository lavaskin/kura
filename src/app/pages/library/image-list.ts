import { HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { computed, effect, inject, Injectable, signal, untracked } from '@angular/core';
import { ImageChoice, LibraryImage, Rating } from '@app/models/library-image';
import { ImagesService } from '@app/services/images.service';
import { LibrariesService } from '@app/services/libraries.service';
import { apiErrorMessage } from '@app/shared/api';
import { browseFilter, browseFilterKey, browseQueryKey, injectBrowseQuery, orderOf } from '@app/shared/browse-query';
import { Selection } from '@app/shared/selection';
import { RecentSearches } from './recent-searches';

const CATCH_UP_PAGE = 500;

@Injectable()
export class ImageList {
	private readonly service = inject(ImagesService);
	private readonly recentSearches = inject(RecentSearches);

	readonly library = inject(LibrariesService).open;
	readonly libraryId = computed(() => this.library()?.id ?? null);
	readonly query = injectBrowseQuery(this.library);
	private readonly unavailable = computed(() => this.library()?.state === 'unavailable');
	private readonly newestImageId = computed(() => this.library()?.newestImageId ?? 0);
	private readonly restoredAt = computed(() => this.library()?.restoredAt ?? null);
	private readonly imported = computed(() => ({ id: this.library()?.id ?? null, at: this.library()?.importedAt ?? null }), {
		equal: (a, b) => a.id === b.id && a.at === b.at,
	});

	readonly images = signal<LibraryImage[]>([]);
	readonly loaded = signal(false);
	readonly error = signal<unknown>(null);
	readonly searchError = computed(() => {
		const error = this.error();
		return error instanceof HttpErrorResponse && error.status === HttpStatusCode.BadRequest && this.query().search !== ''
			? apiErrorMessage(error)
			: null;
	});
	readonly loadingMore = signal(false);
	readonly newer = signal<LibraryImage[]>([]);
	readonly newerMore = signal(false);
	readonly importedWaiting = signal(false);
	private readonly next = signal<string | null>(null);
	readonly more = computed(() => this.next() !== null);
	readonly newestLoaded = computed(() => this.images().reduce((newest, image) => Math.max(newest, image.id), 0));

	private readonly selection = new Selection(() => this.images().map((image) => image.id));
	readonly everything = signal<{ count: number; through: number } | null>(null);
	readonly selectedCount = computed(() => this.everything()?.count ?? this.selection.ids().size);
	readonly choice = computed<ImageChoice | null>(
		() => {
			const everything = this.everything();
			if (everything) return { matching: browseFilter(this.query()), through: everything.through };
			const ids = [...this.selection.ids()].sort((a, b) => a - b);
			return ids.length > 0 ? { ids } : null;
		},
		{ equal: (a, b) => JSON.stringify(a) === JSON.stringify(b) },
	);
	readonly boxing = signal(false);
	readonly viewerOpen = signal(false);
	readonly lastViewed = signal<{ id: number; query: string } | null>(null);

	private generation = 0;
	private shown: { id: string; query: string; filter: string; restoredAt: string | null } | null = null;
	private seenNewest = 0;
	private seenImportedAt: string | null = null;
	private nextPage: Promise<void> | null = null;
	private refreshing: Promise<void> | null = null;
	private fetchingNewer = false;

	constructor() {
		effect(() => {
			const id = this.libraryId();
			const query = this.query();
			const unavailable = this.unavailable();
			const restoredAt = this.restoredAt();
			if (id === null) return;
			untracked(() => {
				const shown = this.shown;
				const restored = id === shown?.id && restoredAt !== shown.restoredAt;
				if (id !== shown?.id || browseQueryKey(query) !== shown.query || unavailable !== (this.error() !== null) || restored) {
					const reordered =
						id === shown?.id && browseFilterKey(query) === shown.filter && !unavailable && this.error() === null && !restored;
					void this.reload(reordered);
				}
			});
		});
		effect(() => {
			const imported = this.imported();
			untracked(() => {
				if (imported.id === this.shown?.id && imported.at !== this.seenImportedAt) this.importedWaiting.set(true);
			});
		});
		effect(() => {
			const newest = this.newestImageId();
			if (!this.loaded() || this.error() !== null) return;
			if (newest > this.seenNewest) untracked(() => void this.loadNewer());
		});
	}

	reload(keepSelection = false): Promise<void> {
		this.loaded.set(false);
		this.error.set(null);
		this.newer.set([]);
		this.newerMore.set(false);
		if (!keepSelection) this.clearSelection();
		return this.loadFirstPage();
	}

	refresh(): Promise<void> {
		return this.loadFirstPage();
	}

	showNewer(): Promise<void> {
		if (orderOf(this.query()) === 'newest' && !this.newerMore()) {
			const newer = this.newer();
			this.images.update((images) => [...newer, ...images]);
			this.newer.set([]);
			return Promise.resolve();
		}
		this.refreshing ??= this.loadFirstPage().finally(() => (this.refreshing = null));
		return this.refreshing;
	}

	loadMore(limit?: number): Promise<void> {
		if (this.nextPage) return this.nextPage;
		const id = this.libraryId();
		const cursor = this.next();
		if (id === null || cursor === null || this.error() !== null) return Promise.resolve();
		const page = this.loadPage(id, cursor, limit).finally(() => {
			if (this.nextPage === page) this.nextPage = null;
		});
		this.nextPage = page;
		return page;
	}

	async loadThrough(id: number): Promise<boolean> {
		while (!this.isLoaded(id) && this.more() && this.error() === null) {
			const cursor = this.next();
			await this.loadMore(CATCH_UP_PAGE);
			if (this.next() === cursor) break;
		}
		return this.isLoaded(id);
	}

	async archive(ids: readonly number[], archived: boolean): Promise<void> {
		const id = this.libraryId();
		if (id === null) return;
		await this.service.archive(id, [...ids], archived);
		this.archived(ids, archived);
	}

	async rate(ids: readonly number[], rating: Rating): Promise<void> {
		const id = this.libraryId();
		if (id === null) return;
		await this.service.rate(id, [...ids], rating);
		this.rated(ids, rating);
	}

	archived(ids: readonly number[], archived: boolean): void {
		if (this.query().show === (archived ? 'inbox' : 'archived')) {
			this.removed(ids);
			return;
		}
		const changed = new Set(ids);
		this.images.update((images) => images.map((image) => (changed.has(image.id) ? { ...image, archived } : image)));
	}

	rated(ids: readonly number[], rating: Rating): void {
		const changed = new Set(ids);
		this.images.update((images) => images.map((image) => (changed.has(image.id) ? { ...image, rating } : image)));
	}

	isSelected(id: number): boolean {
		const everything = this.everything();
		return everything !== null ? id <= everything.through : this.selection.ids().has(id);
	}

	toggleSelected(id: number): void {
		this.leaveEverything();
		this.selection.toggle(id);
	}

	extendSelection(id: number): void {
		this.leaveEverything();
		this.selection.extendTo(id);
	}

	selectLoaded(): void {
		this.everything.set(null);
		this.selection.selectAll();
	}

	selectEverything(count: number, through: number): void {
		this.everything.set({ count, through });
	}

	recounted(count: number): void {
		const everything = this.everything();
		if (everything === null || everything.count === count) return;
		this.everything.set({ ...everything, count });
		void this.refresh();
	}

	select(ids: Iterable<number>): void {
		this.everything.set(null);
		this.selection.set(ids);
	}

	clearSelection(): void {
		this.everything.set(null);
		this.selection.clear();
	}

	leaveEverything(): ReadonlySet<number> {
		if (this.everything() !== null) this.selectLoaded();
		return this.selection.ids();
	}

	deselectHidden(ids: readonly number[]): void {
		const shown = new Set(this.images().map((image) => image.id));
		this.selection.remove(ids.filter((id) => !shown.has(id)));
	}

	removed(ids: readonly number[]): void {
		const gone = new Set(ids);
		this.images.update((images) => images.filter((image) => !gone.has(image.id)));
		this.newer.update((images) => images.filter((image) => !gone.has(image.id)));
		this.selection.remove(ids);
	}

	private isLoaded(id: number): boolean {
		return this.images().some((image) => image.id === id);
	}

	private async loadFirstPage(): Promise<void> {
		const id = this.libraryId();
		if (id === null) return;
		const query = this.query();
		const generation = ++this.generation;
		this.shown = { id, query: browseQueryKey(query), filter: browseFilterKey(query), restoredAt: this.restoredAt() };
		this.seenNewest = this.newestImageId();
		this.seenImportedAt = this.imported().at;
		this.importedWaiting.set(false);
		this.next.set(null);
		this.nextPage = null;
		this.loadingMore.set(false);
		try {
			const page = await this.service.page(id, query);
			if (generation !== this.generation) return;
			this.images.set(page.images);
			this.next.set(page.next);
			this.newer.set([]);
			this.newerMore.set(false);
			this.loaded.set(true);
			if (query.search !== '') this.recentSearches.add(id, query.search);
		} catch (error) {
			if (generation === this.generation) this.error.set(error);
		}
	}

	private async loadPage(id: string, cursor: string, limit: number | undefined): Promise<void> {
		const generation = this.generation;
		this.loadingMore.set(true);
		try {
			const page = await this.service.page(id, this.query(), { cursor, limit });
			if (generation !== this.generation) return;
			const known = new Set(this.images().map((image) => image.id));
			this.images.update((images) => [...images, ...page.images.filter((image) => !known.has(image.id))]);
			this.next.set(page.next);
		} catch (error) {
			if (generation === this.generation) this.error.set(error);
		} finally {
			if (generation === this.generation) this.loadingMore.set(false);
		}
	}

	private async loadNewer(): Promise<void> {
		const id = this.libraryId();
		if (id === null || this.fetchingNewer) return;
		this.fetchingNewer = true;
		const generation = this.generation;
		const after = this.seenNewest;
		const newest = this.newestImageId();
		try {
			const page = await this.service.page(id, this.query(), { after });
			if (generation !== this.generation) return;
			this.seenNewest = Math.max(this.seenNewest, newest);
			const known = new Set([...this.images(), ...this.newer()].map((image) => image.id));
			const fresh = page.images.filter((image) => !known.has(image.id));
			if (page.next !== null) this.newerMore.set(true);
			if (fresh.length > 0) this.newer.update((newer) => [...fresh, ...newer]);
		} catch {
			return;
		} finally {
			this.fetchingNewer = false;
		}
		if (this.newestImageId() > this.seenNewest) void this.loadNewer();
	}
}
