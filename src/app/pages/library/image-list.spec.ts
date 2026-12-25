import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { Library } from '@app/models/library';
import { ImageChoice, ImagePage, LibraryImage, SelectedImages } from '@app/models/library-image';
import { ImagesService, PageRequest } from '@app/services/images.service';
import { LibrariesService } from '@app/services/libraries.service';
import { BrowseQuery } from '@app/shared/browse-query';
import { of } from 'rxjs';
import { ImageList } from './image-list';
import { MatchingImages } from './matching-images';
import { SelectionSummary } from './selection-summary';

const PAGE = 100;

function imageOf(id: number): LibraryImage {
	return { id, archived: false, rating: 'general', mediaType: 'image', set: null } as LibraryImage;
}

function setUp(count: number, params: Record<string, string> = {}, ratings = false) {
	const kept = Array.from({ length: count }, (_, i) => imageOf(i + 1));
	const library = signal({ id: 'teyvat', state: 'ready', imageCount: count, newestImageId: count, importedAt: null, restoredAt: null, ratings } as Library);
	const requests: PageRequest[] = [];
	const held: { request: PageRequest; release: () => void; fail: () => void }[] = [];
	const state = { hold: false };
	const matching = (query: BrowseQuery): LibraryImage[] =>
		kept
			.filter((image) => query.show === 'all' || image.archived === (query.show === 'archived'))
			.filter((image) => query.search !== 'inbox' || !image.archived)
			.sort((a, b) => b.id - a.id);
	const service = {
		page: async (_: string, query: BrowseQuery, request: PageRequest = {}): Promise<ImagePage> => {
			requests.push(request);
			const { after, cursor, limit = PAGE } = request;
			const from = matching(query).filter((image) => (after === undefined || image.id > after) && (cursor === undefined || image.id < Number(cursor)));
			const images = from.slice(0, limit).map((image) => ({ ...image }));
			const page = { images, next: from.length > limit ? String(images[images.length - 1].id) : null };
			if (state.hold) await new Promise<void>((resolve, reject) => held.push({ request, release: resolve, fail: () => reject(new Error('lost')) }));
			return page;
		},
		archive: async (_: string, ids: number[], archived: boolean): Promise<void> => {
			for (const image of kept) if (ids.includes(image.id)) image.archived = archived;
		},
		count: async (_: string, query: BrowseQuery, through: number): Promise<number> => matching(query).filter((image) => image.id <= through).length,
		selected: async (_: string, choice: ImageChoice): Promise<SelectedImages> => ({
			count: 'ids' in choice ? choice.ids.length : matching({ show: choice.matching.archived === false ? 'inbox' : 'all' } as BrowseQuery).length,
			inbox: 0,
			archived: 0,
			files: 0,
			ratings: [],
			tags: [],
			inSet: 0,
			sets: 0,
		}),
	};
	TestBed.configureTestingModule({
		providers: [
			ImageList,
			MatchingImages,
			SelectionSummary,
			{ provide: ImagesService, useValue: service },
			{ provide: LibrariesService, useValue: { open: library } },
			{ provide: ActivatedRoute, useValue: { queryParamMap: of(convertToParamMap(params)) } },
		],
	});
	const list = TestBed.inject(ImageList);
	const addImage = (): number => {
		const id = kept.length + 1;
		kept.push(imageOf(id));
		library.update((library) => ({ ...library, imageCount: id, newestImageId: id }));
		TestBed.tick();
		return id;
	};
	const release = (which: (request: PageRequest) => boolean): void => {
		for (const waiting of held.filter(({ request }) => which(request))) {
			held.splice(held.indexOf(waiting), 1);
			waiting.release();
		}
	};
	const loaded = (): Promise<void> => {
		TestBed.tick();
		return vi.waitFor(() => expect(list.loaded() && !list.loadingFirstPage()).toBe(true));
	};
	return { list, kept, state, requests, held, addImage, release, loaded };
}

function shown(list: ImageList): number[] {
	return [...list.newer(), ...list.images()].map((image) => image.id);
}

const forNewer = (request: PageRequest): boolean => request.after !== undefined;

describe('ImageList', () => {
	it('keeps an image that arrives while the grid reloads in place (regression: the reload emptied the new images it had not read)', async () => {
		const { list, state, held, addImage, release, loaded } = setUp(3);
		await loaded();
		state.hold = true;
		const reloading = list.refreshInPlace();
		await vi.waitFor(() => expect(held.length).toBe(1));
		const id = addImage();
		state.hold = false;
		release(forNewer);
		await new Promise((resolve) => setTimeout(resolve));
		release(() => true);
		await reloading;

		await vi.waitFor(() => {
			TestBed.tick();
			expect(shown(list)).toEqual([id, 3, 2, 1]);
		});
	});

	it('looks again for an image that arrives while a request for new images is made out of date by a reload (regression: nothing asked for it again)', async () => {
		const { list, state, held, addImage, release, loaded } = setUp(3);
		await loaded();
		state.hold = true;
		addImage();
		await vi.waitFor(() => expect(held.length).toBe(1));
		const reloading = list.refreshInPlace();
		release((request) => !forNewer(request));
		await reloading;
		const second = addImage();
		state.hold = false;
		release(forNewer);

		await vi.waitFor(() => {
			TestBed.tick();
			expect(shown(list)).toEqual([second, 4, 3, 2, 1]);
		});
	});

	it('applies an archive after a reload that read the image before it', async () => {
		const { list, state, held, release, loaded } = setUp(3, { show: 'inbox' });
		await loaded();
		state.hold = true;
		const reloading = list.refreshInPlace();
		await vi.waitFor(() => expect(held.length).toBe(1));
		const archiving = list.archive([2], true);
		state.hold = false;
		release(() => true);
		await Promise.all([reloading, archiving]);

		expect(shown(list)).toEqual([3, 1]);
	});

	it('keeps an image deleted while a page is loading out of the grid once the page arrives', async () => {
		const { list, state, held, release, loaded } = setUp(130);
		await loaded();
		state.hold = true;
		const more = list.loadMore();
		list.removed([5]);
		release(() => true);
		await more;
		expect(shown(list)).not.toContain(5);

		const reloading = list.refreshInPlace();
		list.removed([128]);
		state.hold = false;
		expect(held.length).toBe(1);
		release(() => true);
		await reloading;
		expect(shown(list)).not.toContain(128);
	});

	it('looks again for an image that arrives while a request for new images is failing', async () => {
		const { list, state, held, addImage, loaded } = setUp(3);
		await loaded();
		state.hold = true;
		addImage();
		await vi.waitFor(() => expect(held.length).toBe(1));
		const second = addImage();
		state.hold = false;
		held[0].fail();

		await vi.waitFor(() => expect(shown(list)).toEqual([second, 4, 3, 2, 1]));
	});

	it('loads an image moved to the inbox in the viewer into a search for the inbox', async () => {
		const { list, kept, loaded } = setUp(3, { q: 'inbox' });
		kept[1].archived = true;
		await loaded();
		expect(shown(list)).toEqual([3, 1]);

		await list.archive([2], false);
		await loaded();

		expect(shown(list)).toEqual([3, 2, 1]);
	});

	const archived = { ...imageOf(1), archived: true };
	const explicit: LibraryImage = { ...imageOf(1), rating: 'explicit' };
	it.each<{ why: string; params: Record<string, string>; image: LibraryImage; set: LibraryImage[] }>([
		{ why: 'its inbox filter', params: { show: 'inbox' }, image: archived, set: [] },
		{ why: 'its media filter', params: { media: 'video' }, image: imageOf(1), set: [] },
		{ why: 'safe mode, with a safe image in its set that the filter leaves out', params: { show: 'inbox' }, image: explicit, set: [explicit, { ...archived, id: 2 }] },
	])("doesn't page for an image the grid leaves out: $why (regression: closing the viewer on one loaded every page)", async ({ params, image, set }) => {
		const { list, requests, loaded } = setUp(1200, params, true);
		await loaded();
		const before = requests.length;
		list.lastViewed.set({ image, set, query: '' });

		expect(await list.loadThrough(1)).toBe(false);
		expect(requests.length).toBe(before);
	});

	it('stops paging for an image once it is archived out of the filter', async () => {
		const { list, kept, state, requests, held, release, loaded } = setUp(1200, { show: 'inbox' });
		await loaded();
		list.lastViewed.set({ image: { ...kept[0] }, set: [], query: '' });
		state.hold = true;
		const looking = list.loadThrough(1);
		await vi.waitFor(() => expect(held.length).toBe(1));
		await list.archive([1], true);
		state.hold = false;
		const before = requests.length;
		release(() => true);

		expect(await looking).toBe(false);
		expect(requests.length).toBe(before);
	});
});

describe('MatchingImages', () => {
	it('gives no count once the grid fails to load, even with every image selected', async () => {
		const { list, state, held, loaded } = setUp(700);
		const matching = TestBed.inject(MatchingImages);
		const summary = TestBed.inject(SelectionSummary);
		await loaded();
		await vi.waitFor(() => {
			TestBed.tick();
			expect(matching.count()).toMatchObject({ kind: 'counted', total: 700 });
		});
		summary.selectAll();
		expect(matching.count()).toMatchObject({ kind: 'counted', total: 700 });

		state.hold = true;
		const loading = list.loadMore();
		await vi.waitFor(() => expect(held.length).toBe(1));
		held[0].fail();
		await loading;

		expect(matching.count()).toEqual({ kind: 'none' });
	});

	it('keeps a count while a selection of every image that no longer matches is loaded again', async () => {
		const { list, kept, state, held, release, loaded } = setUp(700, { show: 'inbox' });
		const matching = TestBed.inject(MatchingImages);
		const summary = TestBed.inject(SelectionSummary);
		await loaded();
		await vi.waitFor(() => {
			TestBed.tick();
			expect(matching.count().kind).toBe('counted');
		});
		summary.selectAll();
		TestBed.tick();
		for (const image of kept) image.archived = true;
		state.hold = true;
		summary.reload();
		await vi.waitFor(() => {
			TestBed.tick();
			expect(held.length).toBe(1);
			expect(matching.count()).toMatchObject({ kind: 'counted', total: 0 });
		});
		expect(list.loadingFirstPage()).toBe(true);
		expect(summary.selectAllState()).toEqual({ kind: 'none' });
		release(() => true);
	});
});

describe('SelectionSummary', () => {
	it('says nothing is selected once Select all matches nothing, and offers it again when an image arrives (regression: the panel said "All 0 selected")', async () => {
		const { list, kept, addImage, loaded } = setUp(130, { show: 'inbox' });
		const summary = TestBed.inject(SelectionSummary);
		await loaded();
		await vi.waitFor(() => {
			TestBed.tick();
			expect(summary.selectAllState()).toEqual({ kind: 'offer', total: 130 });
		});
		summary.selectAll();
		TestBed.tick();
		expect(summary.selectAllState()).toEqual({ kind: 'all', total: 130 });
		for (const image of kept) image.archived = true;
		summary.reload();

		await vi.waitFor(() => {
			TestBed.tick();
			expect(list.selectedCount()).toBe(0);
		});
		expect(summary.selectAllState()).toEqual({ kind: 'none' });
		await loaded();
		expect(summary.selectAllState()).toEqual({ kind: 'none' });

		addImage();
		await vi.waitFor(() => expect(list.newer().length).toBe(1));
		await list.showNewer();
		expect(summary.selectAllState()).toEqual({ kind: 'offer', total: 1 });

		const second = addImage();
		await vi.waitFor(() => expect(list.newer().length).toBe(1));
		await list.showNewer();
		list.toggleSelected(second);
		expect(list.choice()).toEqual({ ids: [second] });
	});

	it('goes on offering every image while the grid reloads in place, and counts again when an archive in the viewer finishes after it closes', async () => {
		const { list, state, release, loaded } = setUp(700, { show: 'inbox' });
		const summary = TestBed.inject(SelectionSummary);
		await loaded();
		const offers = (total: number): Promise<void> =>
			vi.waitFor(() => {
				TestBed.tick();
				expect(summary.selectAllState()).toEqual({ kind: 'offer', total });
			});
		await offers(700);

		state.hold = true;
		const reloading = list.refreshInPlace();
		TestBed.tick();
		expect(summary.selectAllState()).toEqual({ kind: 'offer', total: 700 });
		state.hold = false;
		release(() => true);
		await reloading;

		list.viewerOpen.set(true);
		TestBed.tick();
		list.viewerOpen.set(false);
		TestBed.tick();
		await offers(700);
		await list.archive([1], true);
		await offers(699);
	});
});
