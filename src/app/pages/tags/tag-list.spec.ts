import { TestBed } from '@angular/core/testing';
import { Tag, TagList as TagPage } from '@app/models/tag';
import { TagListRequest, TagsService } from '@app/services/tags.service';
import { TagList, TagQuery } from './tag-list';

const QUERY: TagQuery = { search: '', categories: [], sort: 'name' };

function setUp(count: number) {
	const kept: Tag[] = Array.from({ length: count }, (_, i) => ({ id: i + 1, name: `tag_${i + 1}`, categoryId: 1, count: 0 }));
	const held: (() => void)[] = [];
	const state = { hold: false, fail: false };
	const list = async (_: string, { offset = 0, limit = 100 }: TagListRequest): Promise<TagPage> => {
		if (state.fail) throw new Error('unreachable');
		const page = { tags: kept.slice(offset, offset + limit), total: kept.length };
		if (state.hold) await new Promise<void>((resolve) => held.push(resolve));
		return page;
	};
	TestBed.configureTestingModule({ providers: [TagList, { provide: TagsService, useValue: { list } }] });
	const release = (): void => {
		state.hold = false;
		for (const resolve of held.splice(0)) resolve();
	};
	const deleteTag = (id: number): void => {
		kept.splice(kept.findIndex((tag) => tag.id === id), 1);
	};
	return { list: TestBed.inject(TagList), state, release, deleteTag };
}

function ids(list: TagList): number[] {
	return list.tags().map((tag) => tag.id);
}

describe('TagList', () => {
	it('keeps every page loaded, and the one Show more was loading, when a tag is deleted', async () => {
		const { list, state, release, deleteTag } = setUp(700);
		await list.load('teyvat', QUERY);
		await list.loadMore();
		state.hold = true;
		const more = list.loadMore();
		deleteTag(5);
		state.hold = false;
		list.deleted('teyvat', 5);
		release();
		await more;

		await vi.waitFor(() => expect(list.tags().length).toBe(600));
		expect(ids(list)).not.toContain(5);
		expect(new Set(ids(list)).size).toBe(600);
		expect(list.total()).toBe(699);
		expect(list.loadingMore()).toBe(false);
	});

	it('counts a deleted tag once when a page loaded before its delete was answered already left it out', async () => {
		const { list, deleteTag } = setUp(450);
		await list.load('teyvat', QUERY);
		deleteTag(5);
		await list.loadMore();
		list.deleted('teyvat', 5);

		await vi.waitFor(() => expect(list.total()).toBe(449));
		expect(ids(list)).toEqual(Array.from({ length: 401 }, (_, i) => i + 1).filter((id) => id !== 5));
	});

	it('keeps the rows when loading again after a delete fails, but not when a query does', async () => {
		const { list, state, deleteTag } = setUp(3);
		await list.load('teyvat', QUERY);
		state.fail = true;
		deleteTag(2);
		list.deleted('teyvat', 2);
		await Promise.resolve();
		expect(ids(list)).toEqual([1, 3]);
		expect(list.error()).toBeNull();

		await list.load('teyvat', { ...QUERY, search: 'tag' });
		expect(list.error()).not.toBeNull();
	});

	it("empties at once for another library, whose tags' ids mean other tags", async () => {
		const { list } = setUp(3);
		await list.load('teyvat', QUERY);
		const loading = list.load('cars', QUERY);
		expect(list.loaded()).toBe(false);
		expect(ids(list)).toEqual([]);
		list.deleted('teyvat', 1);
		await loading;
		expect(ids(list)).toEqual([1, 2, 3]);
	});
});
