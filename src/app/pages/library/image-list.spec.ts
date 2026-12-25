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
import { SelectionSummary } from './selection-summary';

const PAGE = 100;

function setUp(count: number, params: Record<string, string> = {}) {
	const kept = Array.from({ length: count }, (_, i) => ({ id: i + 1, archived: false, rating: 'general', set: null }) as LibraryImage);
	const library = signal({ id: 'teyvat', state: 'ready', imageCount: count, newestImageId: count, importedAt: null, restoredAt: null } as Library);
	const requests: PageRequest[] = [];
	const held: { request: PageRequest; release: () => void }[] = [];
	const state = { hold: false };
	const matching = (query: BrowseQuery): LibraryImage[] =>
		kept.filter((image) => query.show === 'all' || image.archived === (query.show === 'archived')).sort((a, b) => b.id - a.id);
	const service = {
		page: async (_: string, query: BrowseQuery, request: PageRequest = {}): Promise<ImagePage> => {
			requests.push(request);
			const { after, cursor, limit = PAGE } = request;
			const from = matching(query).filter((image) => (after === undefined || image.id > after) && (cursor === undefined || image.id < Number(cursor)));
			const images = from.slice(0, limit).map((image) => ({ ...image }));
			const page = { images, next: from.length > limit ? String(images[images.length - 1].id) : null };
			if (state.hold) await new Promise<void>((resolve) => held.push({ request, release: resolve }));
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
			SelectionSummary,
			{ provide: ImagesService, useValue: service },
			{ provide: LibrariesService, useValue: { open: library } },
			{ provide: ActivatedRoute, useValue: { queryParamMap: of(convertToParamMap(params)) } },
		],
	});
	const list = TestBed.inject(ImageList);
	const addImage = (): number => {
		const id = kept.length + 1;
		kept.push({ id, archived: false, rating: 'general', set: null } as LibraryImage);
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

	it("doesn't page for an image opened from its address that the grid's filter leaves out", async () => {
		const { list, kept, requests, loaded } = setUp(1200, { show: 'inbox' });
		kept[0].archived = true;
		await loaded();
		const before = requests.length;

		expect(await list.loadThrough({ image: { ...kept[0] }, set: [], query: '' })).toBe(false);
		expect(requests.length).toBe(before);
	});
});

describe('SelectionSummary', () => {
	it('says nothing is selected once Select all matches nothing, and offers it again when an image arrives', async () => {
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
	});
});
