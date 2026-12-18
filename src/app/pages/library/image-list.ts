import { computed, effect, inject, Injectable, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute } from '@angular/router';
import { injectDeleteImages } from '@app/components/delete-images-dialog/delete-images-dialog';
import { LibraryImage } from '@app/models/library-image';
import { ImagesService } from '@app/services/images.service';
import { LibrariesService } from '@app/services/libraries.service';
import { apiErrorMessage } from '@app/shared/api';
import { browseQueryFrom, browseQueryKey } from '@app/shared/browse-query';

@Injectable()
export class ImageList {
	private readonly service = inject(ImagesService);
	private readonly deleteImages = injectDeleteImages();
	private readonly queryParams = toSignal(inject(ActivatedRoute).queryParamMap, { requireSync: true });

	readonly library = inject(LibrariesService).open;
	readonly libraryId = computed(() => this.library()?.id ?? null);
	readonly query = computed(() => browseQueryFrom(this.queryParams()), {
		equal: (a, b) => browseQueryKey(a) === browseQueryKey(b),
	});
	private readonly unavailable = computed(() => this.library()?.state === 'unavailable');
	private readonly newestImageId = computed(() => this.library()?.newestImageId ?? 0);

	readonly images = signal<LibraryImage[]>([]);
	readonly loaded = signal(false);
	readonly error = signal<unknown>(null);
	readonly loadingMore = signal(false);
	readonly newer = signal<LibraryImage[]>([]);
	readonly newerMore = signal(false);
	private readonly next = signal<string | null>(null);
	readonly more = computed(() => this.next() !== null);

	readonly selected = signal<ReadonlySet<number>>(new Set());
	readonly selectedImages = computed(() => this.images().filter((image) => this.selected().has(image.id)));
	readonly viewerOpen = signal(false);
	readonly lastViewed = signal<number | null>(null);
	readonly acting = signal(false);
	readonly actionError = signal<string | null>(null);

	private generation = 0;
	private shown: { id: string; query: string } | null = null;
	private seenNewest = 0;
	private fetchingNewer = false;
	private refreshing = false;
	private anchor: number | null = null;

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
			const newest = this.newestImageId();
			if (!this.loaded() || this.error() !== null) return;
			if (newest > this.seenNewest) untracked(() => void this.loadNewer());
		});
	}

	async reload(): Promise<void> {
		const id = this.libraryId();
		if (id === null) return;
		const query = this.query();
		const generation = ++this.generation;
		this.shown = { id, query: browseQueryKey(query) };
		this.seenNewest = this.newestImageId();
		this.loaded.set(false);
		this.error.set(null);
		this.next.set(null);
		this.loadingMore.set(false);
		this.newer.set([]);
		this.newerMore.set(false);
		this.clearSelection();
		try {
			const page = await this.service.page(id, query);
			if (generation !== this.generation) return;
			this.images.set(page.images);
			this.next.set(page.next);
			this.loaded.set(true);
		} catch (error) {
			if (generation === this.generation) this.error.set(error);
		}
	}

	async loadMore(): Promise<void> {
		const id = this.libraryId();
		const cursor = this.next();
		if (id === null || cursor === null || this.loadingMore() || this.error() !== null) return;
		const generation = this.generation;
		this.loadingMore.set(true);
		try {
			const page = await this.service.page(id, this.query(), { cursor });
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

	async showNewer(): Promise<void> {
		const id = this.libraryId();
		if (id === null) return;
		if (this.query().sort === 'newest' && !this.newerMore()) {
			const newer = this.newer();
			this.images.update((images) => [...newer, ...images]);
			this.newer.set([]);
			return;
		}
		if (this.refreshing) return;
		this.refreshing = true;
		const generation = ++this.generation;
		this.seenNewest = this.newestImageId();
		try {
			const page = await this.service.page(id, this.query());
			if (generation !== this.generation) return;
			this.images.set(page.images);
			this.next.set(page.next);
			this.newer.set([]);
			this.newerMore.set(false);
		} catch (error) {
			if (generation === this.generation) this.error.set(error);
		} finally {
			this.refreshing = false;
		}
	}

	toggle(id: number): void {
		this.anchor = id;
		this.selected.update((selected) => {
			const next = new Set(selected);
			if (!next.delete(id)) next.add(id);
			return next;
		});
	}

	selectRange(id: number): void {
		const images = this.images();
		const from = images.findIndex((image) => image.id === this.anchor);
		const to = images.findIndex((image) => image.id === id);
		if (from < 0 || to < 0) {
			this.toggle(id);
			return;
		}
		const range = images.slice(Math.min(from, to), Math.max(from, to) + 1).map((image) => image.id);
		this.selected.update((selected) => new Set([...selected, ...range]));
	}

	selectAll(): void {
		this.selected.set(new Set(this.images().map((image) => image.id)));
	}

	clearSelection(): void {
		this.selected.set(new Set());
		this.anchor = null;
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

	async archiveSelected(archived: boolean): Promise<void> {
		this.actionError.set(null);
		this.acting.set(true);
		try {
			await this.archive(this.selectedImages().map((image) => image.id), archived);
			this.clearSelection();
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
		this.selected.update((selected) => new Set([...selected].filter((id) => !gone.has(id))));
	}

	private async loadNewer(): Promise<void> {
		const id = this.libraryId();
		if (id === null || this.fetchingNewer) return;
		this.fetchingNewer = true;
		const generation = this.generation;
		const after = this.seenNewest;
		this.seenNewest = this.newestImageId();
		try {
			const page = await this.service.page(id, this.query(), { after });
			if (generation !== this.generation) return;
			const known = new Set([...this.images(), ...this.newer()].map((image) => image.id));
			const fresh = page.images.filter((image) => !known.has(image.id));
			if (page.next !== null) this.newerMore.set(true);
			if (fresh.length > 0) this.newer.update((newer) => [...fresh, ...newer]);
			if (this.newestImageId() > this.seenNewest) setTimeout(() => void this.loadNewer());
		} catch {
			return;
		} finally {
			this.fetchingNewer = false;
		}
	}
}
