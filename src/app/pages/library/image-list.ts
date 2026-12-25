import { HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { computed, effect, inject, Injectable, signal, untracked } from '@angular/core';
import { FoldedImage, ImageChoice, ImagesChange, ImageSet, LibraryImage, Rating } from '@app/models/library-image';
import { ImagesService } from '@app/services/images.service';
import { LibrariesService } from '@app/services/libraries.service';
import { apiErrorMessage } from '@app/shared/api';
import { browseFilter, browseFilterKey, browseQueryKey, filterLeavesOut, injectBrowseQuery, orderOf } from '@app/shared/browse-query';
import { safeModeHides } from '@app/shared/safe-mode';
import { Selection } from '@app/shared/selection';
import { tileIds, tileImages } from '@app/shared/tiles';
import { RecentSearches } from './recent-searches';

const CATCH_UP_PAGE = 500;

export interface Viewed {
	image: LibraryImage;
	set: readonly LibraryImage[];
	query: string;
}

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
	private readonly loadedIds = computed(() => new Set(this.images().flatMap(tileIds)));
	readonly loadedImageCount = computed(() => this.images().reduce((sum, image) => sum + (image.set?.images.length ?? 1), 0));
	readonly newestLoaded = computed(() =>
		this.images().reduce((newest, image) => Math.max(newest, ...tileIds(image)), 0),
	);

	private readonly selection = new Selection(() => this.images().map(tileIds));
	readonly everything = signal<{ count: number; through: number } | null>(null);
	readonly selectedCount = computed(() => this.everything()?.count ?? this.selection.ids().size);
	readonly choice = computed<ImageChoice | null>(
		() => {
			const everything = this.everything();
			if (everything) return { matching: browseFilter(this.query()), through: everything.through };
			const selected = this.selection.ids();
			if (selected.size === 0) return null;
			const ids: number[] = [];
			const seen = new Set<number>();
			for (const image of this.images()) {
				for (const id of tileIds(image)) {
					if (selected.has(id) && !seen.has(id)) {
						ids.push(id);
						seen.add(id);
					}
				}
			}
			for (const id of [...selected].sort((a, b) => a - b)) {
				if (!seen.has(id)) ids.push(id);
			}
			return { ids };
		},
		{ equal: (a, b) => JSON.stringify(a) === JSON.stringify(b) },
	);
	readonly boxing = signal(false);
	readonly viewerOpen = signal(false);
	readonly lastViewed = signal<Viewed | null>(null);
	readonly viewerEdits = signal(0);
	private readonly firstPage = signal<Promise<void> | null>(null);
	readonly loadingFirstPage = computed(() => this.firstPage() !== null);

	private generation = 0;
	private shown: { id: string; query: string; filter: string; restoredAt: string | null } | null = null;
	private seenNewest = 0;
	private seenImportedAt: string | null = null;
	private nextPage: Promise<void> | null = null;
	private readonly reads = new Set<(() => void)[]>();
	private readonly known = new Map<number, LibraryImage>();
	private unfilled: number[] = [];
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
			this.checkNewer();
		});
	}

	reload(keepSelection = false): Promise<void> {
		this.loaded.set(false);
		this.error.set(null);
		this.newer.set([]);
		this.newerMore.set(false);
		this.next.set(null);
		if (!keepSelection) this.clearSelection();
		return this.loadFirstPage();
	}

	refresh(): Promise<void> {
		return this.loadFirstPage();
	}

	refreshInPlace(): Promise<void> {
		return this.loadFirstPage(this.images().length);
	}

	showNewer(): Promise<void> {
		if (orderOf(this.query()) === 'newest' && !this.newerMore()) {
			const newer = this.newer();
			this.images.update((images) => [...newer, ...images]);
			this.newer.set([]);
			return Promise.resolve();
		}
		return this.firstPage() ?? this.loadFirstPage();
	}

	loadMore(limit?: number): Promise<void> {
		if (this.nextPage) return this.nextPage;
		const id = this.libraryId();
		const cursor = this.next();
		if (id === null || cursor === null || this.error() !== null || this.loadingFirstPage()) return Promise.resolve();
		const page = this.loadPage(id, cursor, limit).finally(() => {
			if (this.nextPage === page) this.nextPage = null;
		});
		this.nextPage = page;
		return page;
	}

	async loadThrough(id: number): Promise<boolean> {
		const query = this.query();
		await this.firstPageLoaded();
		while (this.query() === query && !this.isLoaded(id) && this.canShowViewed(id) && this.more() && this.error() === null) {
			const cursor = this.next();
			await this.loadMore(CATCH_UP_PAGE);
			if (this.next() === cursor && !this.loadingFirstPage()) break;
			await this.firstPageLoaded();
		}
		return this.query() === query && this.isLoaded(id);
	}

	async archive(ids: readonly number[], archived: boolean): Promise<void> {
		const id = this.libraryId();
		if (id === null) return;
		await this.service.archive(id, [...ids], archived);
		this.changedInViewer(ids, { archived });
	}

	async rate(ids: readonly number[], rating: Rating): Promise<void> {
		const id = this.libraryId();
		if (id === null) return;
		await this.service.rate(id, [...ids], rating);
		this.changedInViewer(ids, { rating });
	}

	changedInViewer(ids: readonly number[], change: ImagesChange): void {
		if (change.archived !== undefined) this.archived(ids, change.archived);
		if (change.rating !== undefined) this.rated(ids, change.rating);
		this.viewerEdits.update((edits) => edits + 1);
		const shown = !this.loadingFirstPage() && ids.every((id) => this.loadedIds().has(id));
		if (!shown && this.canBringIn(change)) void this.refreshInPlace();
	}

	archived(ids: readonly number[], archived: boolean): void {
		const changed = new Set(ids);
		this.changeViewed(changed, { archived });
		if (this.query().show === (archived ? 'inbox' : 'archived')) {
			this.change(() => this.dropped(ids, [], false));
			return;
		}
		this.change(() => this.images.update((images) => images.map((image) => (changed.has(image.id) ? { ...image, archived } : image))));
	}

	rated(ids: readonly number[], rating: Rating): void {
		const changed = new Set(ids);
		this.changeViewed(changed, { rating });
		if (this.query().safe && safeModeHides(rating)) {
			this.change(() => this.dropped(ids, [], true));
			return;
		}
		this.change(() => this.images.update((images) => images.map((image) => (changed.has(image.id) ? { ...image, rating } : image))));
	}

	isSelected(id: number): boolean {
		const everything = this.everything();
		if (everything === null) return this.selection.ids().has(id);
		const tile = this.images().find((image) => image.id === id);
		return tile ? tileIds(tile).some((memberId) => memberId <= everything.through) : id <= everything.through;
	}

	selectedFrom(first: LibraryImage): FoldedImage[] {
		const through = this.everything()?.through;
		const selected = this.selection.ids();
		return [first, ...this.images().filter((tile) => tile.id !== first.id)]
			.flatMap(tileImages)
			.filter(({ id }) => (through === undefined ? selected.has(id) : id <= through));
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
		const everything = this.everything();
		if (everything?.count === 0) this.clearSelection();
		else if (everything !== null) this.selectLoaded();
		return this.selection.ids();
	}

	deselectHidden(ids: readonly number[]): void {
		const loaded = this.loadedIds();
		this.selection.remove(ids.filter((id) => !loaded.has(id)));
	}

	removed(ids: readonly number[], endedSets: readonly number[] = []): void {
		this.lastViewed.update((viewed) => (viewed !== null && ids.includes(viewed.image.id) ? null : viewed));
		this.change(() => this.dropped(ids, endedSets, false));
	}

	knowSet(set: ImageSet): void {
		this.change(() => this.remember(set));
	}

	foldedIntoSet(set: ImageSet): void {
		this.change(() => this.fold(set));
	}

	unfoldedFromSets(unfolded: readonly LibraryImage[], endedSets: readonly number[]): void {
		this.change(() => this.unfold(unfolded, endedSets));
	}

	syncSetOrder(set: ImageSet): void {
		this.change(() => this.reorder(set));
	}

	tileFor(imageId: number): LibraryImage | undefined {
		return this.images().find(
			(image) => image.id === imageId || tileIds(image).includes(imageId) || image.set?.hiddenIds.includes(imageId) === true,
		);
	}

	private change(apply: () => void): void {
		apply();
		for (const missed of this.reads) missed.push(apply);
	}

	private async read<T>(request: () => Promise<T>, show: (result: T) => void): Promise<void> {
		const generation = this.generation;
		const missed: (() => void)[] = [];
		this.reads.add(missed);
		try {
			const result = await request();
			if (generation !== this.generation) return;
			show(result);
			for (const apply of missed) apply();
		} finally {
			this.reads.delete(missed);
		}
	}

	private remember(set: ImageSet): void {
		for (const image of set.images) this.known.set(image.id, image);
	}

	private fold(set: ImageSet): void {
		this.remember(set);
		const members = new Set(set.images.map((image) => image.id));
		const loaded = this.loadedIds();
		const folded = set.images.filter((image) => loaded.has(image.id));
		if (folded.length === 0) return;
		const first = folded[0].id;
		const firstIsTile = this.images().some((tile) => tile.id === first);
		const isMember = (tile: LibraryImage): boolean => tileIds(tile).some((id) => members.has(id));
		const hiddenIds = this.images()
			.filter(isMember)
			.flatMap((tile) => tile.set?.hiddenIds ?? []);
		let placed = false;
		this.retile((tile) => {
			if (!isMember(tile)) return [tile];
			if (placed || (firstIsTile && tile.id !== first)) return [];
			placed = true;
			return [this.tileOf(tile, folded, set.id, hiddenIds)];
		});
	}

	private unfold(unfolded: readonly LibraryImage[], endedSets: readonly number[]): void {
		const byId = new Map(unfolded.map((image) => [image.id, { ...image, set: null }]));
		const ended = new Set(endedSets);
		this.retile((tile) => {
			if (!tile.set) return [tile];
			const popped = tile.set.images.flatMap((image) => byId.get(image.id) ?? []);
			const staying = tile.set.images.filter((image) => !byId.has(image.id));
			if (staying.length === 0) return popped;
			const hiddenIds = tile.set.hiddenIds.filter((id) => !byId.has(id));
			return [this.tileOf(tile, staying, ended.has(tile.set.id) ? null : tile.set.id, hiddenIds), ...popped];
		});
	}

	private reorder(set: ImageSet): void {
		this.remember(set);
		const ordered = new Set(set.images.map((image) => image.id));
		this.retile((tile) => {
			if (tile.set?.id !== set.id) return [tile];
			const folded = new Set(tileIds(tile));
			const images = [...set.images.filter((image) => folded.has(image.id)), ...tile.set.images.filter((image) => !ordered.has(image.id))];
			return [this.tileOf(tile, images, set.id)];
		});
	}

	private isLoaded(id: number): boolean {
		return this.tileFor(id) !== undefined;
	}

	private canShowViewed(id: number): boolean {
		const viewed = this.lastViewed();
		if (viewed?.image.id !== id) return false;
		const query = this.query();
		const { image, set } = viewed;
		if (filterLeavesOut(query, image)) return false;
		if (!query.safe) return true;
		const members = [image, ...set.filter((other) => other.id !== id)];
		return members.some((member) => !filterLeavesOut(query, member) && !safeModeHides(member.rating));
	}

	private canBringIn({ archived, rating }: ImagesChange): boolean {
		const { show, search, safe } = this.query();
		const searched = search !== '';
		if (archived !== undefined && (show === 'all' ? searched : archived === (show === 'archived'))) return true;
		return rating !== undefined && (safe ? !safeModeHides(rating) : searched);
	}

	private changeViewed(ids: ReadonlySet<number>, change: Partial<Pick<LibraryImage, 'archived' | 'rating'>>): void {
		this.lastViewed.update((viewed) => (viewed !== null && ids.has(viewed.image.id) ? { ...viewed, image: { ...viewed.image, ...change } } : viewed));
	}

	private async firstPageLoaded(): Promise<void> {
		for (let loading = this.firstPage(); loading !== null; loading = this.firstPage()) await loading;
	}

	private dropped(ids: readonly number[], endedSets: readonly number[], hidden: boolean): void {
		const gone = new Set(ids);
		const ended = new Set(endedSets);
		this.retile((tile) => {
			if (!tile.set) return gone.has(tile.id) ? [] : [tile];
			const staying = tile.set.images.filter((image) => !gone.has(image.id));
			if (staying.length === 0) return [];
			const hiddenIds = hidden
				? [...tile.set.hiddenIds, ...tileIds(tile).filter((id) => gone.has(id))]
				: tile.set.hiddenIds.filter((id) => !gone.has(id));
			return [this.tileOf(tile, staying, ended.has(tile.set.id) ? null : tile.set.id, hiddenIds)];
		});
		this.newer.update((images) => images.filter((image) => !gone.has(image.id)));
		this.selection.remove(ids);
	}

	private retile(change: (tile: LibraryImage) => LibraryImage[]): void {
		this.images.set(this.images().flatMap(change));
		const unfilled = this.unfilled;
		this.unfilled = [];
		for (const id of unfilled) void this.fillTile(id);
	}

	private tileOf(tile: LibraryImage, folded: readonly FoldedImage[], setId: number | null, hiddenIds = tile.set?.hiddenIds ?? []): LibraryImage {
		const images = folded.map(({ id, sha256, fileName }) => ({ id, sha256, fileName }));
		const [first] = images;
		const set = setId === null ? null : { id: setId, images, hiddenIds };
		if (first.id === tile.id) return { ...tile, set };
		const known = this.known.get(first.id);
		if (known) return { ...known, set };
		this.unfilled.push(first.id);
		return { ...tile, ...first, set };
	}

	private async fillTile(imageId: number): Promise<void> {
		const libraryId = this.libraryId();
		if (libraryId === null) return;
		const generation = this.generation;
		const details = await this.service.details(libraryId, imageId, this.query()).catch(() => null);
		if (details === null || generation !== this.generation) return;
		this.images.update((images) => images.map((image) => (image.id === imageId ? { ...details.image, set: image.set } : image)));
	}

	private loadFirstPage(keep = 0): Promise<void> {
		const id = this.libraryId();
		if (id === null) return Promise.resolve();
		const loading = this.readFirstPage(id, keep).finally(() => {
			if (this.firstPage() === loading) this.firstPage.set(null);
		});
		this.firstPage.set(loading);
		return loading;
	}

	private async readFirstPage(id: string, keep: number): Promise<void> {
		const query = this.query();
		const generation = ++this.generation;
		this.shown = { id, query: browseQueryKey(query), filter: browseFilterKey(query), restoredAt: this.restoredAt() };
		this.seenNewest = this.newestImageId();
		this.seenImportedAt = this.imported().at;
		this.importedWaiting.set(false);
		this.nextPage = null;
		this.loadingMore.set(false);
		try {
			await this.read(
				async () => {
					let page = await this.service.page(id, query, keep > 0 ? { limit: CATCH_UP_PAGE } : {});
					const images = [...page.images];
					while (page.next !== null && images.length < keep && generation === this.generation) {
						page = await this.service.page(id, query, { cursor: page.next, limit: CATCH_UP_PAGE });
						images.push(...page.images);
					}
					return { images, next: page.next };
				},
				({ images, next }) => {
					this.known.clear();
					this.images.set(images);
					this.next.set(next);
					this.newer.set([]);
					this.newerMore.set(false);
					this.loaded.set(true);
					if (query.search !== '') this.recentSearches.add(id, query.search);
				},
			);
		} catch (error) {
			if (generation === this.generation) this.error.set(error);
		}
	}

	private async loadPage(id: string, cursor: string, limit: number | undefined): Promise<void> {
		const generation = this.generation;
		this.loadingMore.set(true);
		try {
			await this.read(
				() => this.service.page(id, this.query(), { cursor, limit }),
				(page) => {
					const loaded = this.loadedIds();
					const loadedSets = new Set(this.images().flatMap((image) => (image.set ? [image.set.id] : [])));
					this.images.update((images) => [
						...images,
						...page.images.filter((image) => !loaded.has(image.id) && (image.set === null || !loadedSets.has(image.set.id))),
					]);
					this.next.set(page.next);
				},
			);
		} catch (error) {
			if (generation === this.generation) this.error.set(error);
		} finally {
			if (generation === this.generation) this.loadingMore.set(false);
		}
	}

	private checkNewer(): void {
		const newest = this.newestImageId();
		if (!this.loaded() || this.error() !== null || this.loadingFirstPage()) return;
		if (newest > this.seenNewest) untracked(() => void this.loadNewer());
	}

	private async loadNewer(): Promise<void> {
		const id = this.libraryId();
		if (id === null || this.fetchingNewer) return;
		this.fetchingNewer = true;
		const generation = this.generation;
		const after = this.seenNewest;
		const newest = this.newestImageId();
		let failed = false;
		try {
			await this.read(
				() => this.service.page(id, this.query(), { after }),
				(page) => {
					this.seenNewest = Math.max(this.seenNewest, newest);
					const known = new Set([...this.images(), ...this.newer()].flatMap(tileIds));
					const fresh = page.images.filter((image) => !known.has(image.id));
					if (page.next !== null || page.images.some((image) => image.set !== null)) this.newerMore.set(true);
					if (fresh.length > 0) this.newer.update((newer) => [...fresh, ...newer]);
				},
			);
		} catch {
			failed = generation === this.generation;
		} finally {
			this.fetchingNewer = false;
			if (!failed || this.newestImageId() > newest) this.checkNewer();
		}
	}
}
