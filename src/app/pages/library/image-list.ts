import { HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { computed, effect, inject, Injectable, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute } from '@angular/router';
import { injectDeleteImages } from '@app/components/delete-images-dialog/delete-images-dialog';
import { LibraryImage, Rating } from '@app/models/library-image';
import { ImagesService } from '@app/services/images.service';
import { LibrariesService } from '@app/services/libraries.service';
import { apiErrorMessage } from '@app/shared/api';
import { browseQueryFrom, browseQueryKey, orderOf } from '@app/shared/browse-query';
import { SafeMode } from '@app/shared/safe-mode';
import { Selection } from '@app/shared/selection';
import { RecentSearches } from './recent-searches';

const CATCH_UP_PAGE = 500;

@Injectable()
export class ImageList {
	private readonly service = inject(ImagesService);
	private readonly deleteImages = injectDeleteImages();
	private readonly recentSearches = inject(RecentSearches);
	private readonly safeMode = inject(SafeMode);
	private readonly queryParams = toSignal(inject(ActivatedRoute).queryParamMap, { requireSync: true });

	readonly library = inject(LibrariesService).open;
	readonly libraryId = computed(() => this.library()?.id ?? null);
	readonly query = computed(() => browseQueryFrom(this.queryParams(), this.safeMode.appliesTo(this.library())), {
		equal: (a, b) => browseQueryKey(a) === browseQueryKey(b),
	});
	private readonly unavailable = computed(() => this.library()?.state === 'unavailable');
	private readonly newestImageId = computed(() => this.library()?.newestImageId ?? 0);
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

	readonly selection = new Selection(() => this.images().map((image) => image.id));
	readonly selectedImages = computed(() => this.images().filter((image) => this.selection.ids().has(image.id)));
	readonly viewerOpen = signal(false);
	readonly lastViewed = signal<{ id: number; query: string } | null>(null);
	readonly acting = signal(false);
	readonly actionError = signal<string | null>(null);

	private generation = 0;
	private shown: { id: string; query: string } | null = null;
	private seenNewest = 0;
	private seenImportedAt: string | null = null;
	private nextPage: Promise<void> | null = null;
	private refreshing: Promise<void> | null = null;
	private fetchingNewer = false;

	constructor() {
		effect(() => {
			const id = this.libraryId();
			const query = browseQueryKey(this.query());
			const unavailable = this.unavailable();
			if (id === null) return;
			untracked(() => {
				if (id !== this.shown?.id || query !== this.shown.query || unavailable !== (this.error() !== null)) {
					void this.reload();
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

	reload(): Promise<void> {
		this.loaded.set(false);
		this.error.set(null);
		this.newer.set([]);
		this.newerMore.set(false);
		this.selection.clear();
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

	showImported(): Promise<void> {
		return this.loadFirstPage();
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
		const changed = new Set(ids);
		if (this.query().show === (archived ? 'inbox' : 'archived')) {
			this.removed(ids);
		} else {
			this.images.update((images) => images.map((image) => (changed.has(image.id) ? { ...image, archived } : image)));
		}
	}

	async rate(ids: readonly number[], rating: Rating): Promise<void> {
		const id = this.libraryId();
		if (id === null) return;
		await this.service.rate(id, [...ids], rating);
		const changed = new Set(ids);
		this.images.update((images) => images.map((image) => (changed.has(image.id) ? { ...image, rating } : image)));
	}

	async archiveSelected(archived: boolean): Promise<void> {
		this.actionError.set(null);
		this.acting.set(true);
		try {
			await this.archive(this.selectedImages().map((image) => image.id), archived);
			this.selection.clear();
		} catch (error) {
			this.actionError.set(apiErrorMessage(error));
		} finally {
			this.acting.set(false);
		}
	}

	async deleteSelected(): Promise<void> {
		const id = this.libraryId();
		const images = this.selectedImages();
		if (id === null || images.length === 0) return;
		this.actionError.set(null);
		const result = await this.deleteImages(id, images);
		if (result === undefined) return;
		if ('error' in result) {
			this.actionError.set(result.error);
			await this.reload();
		} else {
			this.removed(images.map((image) => image.id));
		}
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
		this.shown = { id, query: browseQueryKey(query) };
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
