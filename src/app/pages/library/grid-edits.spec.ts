import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { SelectedImages } from '@app/models/library-image';
import { TaggedImages } from '@app/models/tag';
import { ImagesService } from '@app/services/images.service';
import { LibrariesService } from '@app/services/libraries.service';
import { GridEdits } from './grid-edits';
import { ImageList } from './image-list';
import { SelectionSummary } from './selection-summary';

function setUp(created: boolean) {
	const tagMany = async (): Promise<TaggedImages> => ({ tagId: 5, ids: [1, 2], created });
	const untagMany = vi.fn(async (): Promise<TaggedImages> => ({ tagId: 5, ids: [1, 2], created: false }));
	const selected = { count: 2, ratings: [], tags: [] } as unknown as SelectedImages;
	const summary = {
		selected: signal(selected),
		current: async () => ({ libraryId: 'teyvat', choice: { ids: [1, 2] }, selected }),
		reload: () => undefined,
	};
	TestBed.configureTestingModule({
		providers: [
			GridEdits,
			{ provide: ImageList, useValue: { libraryId: () => 'teyvat', query: () => ({ search: '' }) } },
			{ provide: SelectionSummary, useValue: summary },
			{ provide: ImagesService, useValue: { tagMany, untagMany } },
			{ provide: LibrariesService, useValue: { openId: signal('teyvat') } },
		],
	});
	const edits = TestBed.inject(GridEdits);
	TestBed.tick();
	return { edits, untagMany };
}

describe('GridEdits', () => {
	it.each([true, false])('undoes a tag added to many, deleting it only if adding it made it (made: %s)', async (created) => {
		const { edits, untagMany } = setUp(created);
		await edits.addTag('long_hair');

		await edits.undo();

		expect(edits.error()).toBeNull();
		expect(untagMany).toHaveBeenCalledExactlyOnceWith('teyvat', { ids: [1, 2] }, 5, created);
	});
});
