import { signal } from '@angular/core';
import { ImageDetails } from '@app/models/library-image';
import { ImageSuggestions, SuggestedTag } from '@app/models/suggestion';
import { ImageTag, ImageTags } from '@app/models/tag';
import { ImagesService } from '@app/services/images.service';
import { SuggestionsService } from '@app/services/suggestions.service';
import { TagsService } from '@app/services/tags.service';
import { ImageEdits } from './image-edits';

const LONG_HAIR = { id: 5, name: 'long_hair', source: 'hand' } as ImageTag;

function suggesting(...tagIds: (number | null)[]): ImageSuggestions {
	return { postId: 1, rating: null, tags: tagIds.map((tagId) => ({ id: 9, name: 'long_hair', tagId }) as SuggestedTag) };
}

function setUp({ created, suggestions = suggesting() }: { created: boolean; suggestions?: ImageSuggestions }) {
	const removeTag = vi.fn(
		async (_library: string, _image: number, tagId: number, deleteIfUnused = false): Promise<ImageTags> => ({
			tagId,
			tags: [],
			created: false,
			deleted: deleteIfUnused,
		}),
	);
	const addTag = async (): Promise<ImageTags> => ({ tagId: LONG_HAIR.id, tags: [LONG_HAIR], created, deleted: false });
	const ofImage = vi.fn(async (): Promise<ImageSuggestions> => suggesting(null));
	const details = signal<ImageDetails | null>({ image: { id: 1 }, tags: [], suggestions, set: null } as unknown as ImageDetails);
	const edits = new ImageEdits(
		{ addTag, removeTag } as unknown as ImagesService,
		{ ofImage } as unknown as SuggestionsService,
		{} as TagsService,
		null,
		() => 'teyvat',
		details,
	);
	return { edits, details, removeTag, ofImage };
}

describe('ImageEdits', () => {
	it('undoes a tag it made by asking for it to be deleted, says it was, and shows a suggestion that matched it as new', async () => {
		const { edits, details, removeTag } = setUp({ created: true, suggestions: suggesting(LONG_HAIR.id) });
		await edits.tag('long_hair');

		const undone = await edits.undo();

		expect(removeTag).toHaveBeenCalledExactlyOnceWith('teyvat', 1, LONG_HAIR.id, true);
		expect(undone?.deletedTagId).toBe(LONG_HAIR.id);
		expect(details()?.tags).toEqual([]);
		expect(details()?.suggestions).toEqual(suggesting(null));
	});

	it('undoes a tag that was there already without deleting it', async () => {
		const { edits, removeTag, ofImage } = setUp({ created: false, suggestions: suggesting(LONG_HAIR.id) });
		await edits.tag('long_hair');

		const undone = await edits.undo();

		expect(removeTag).toHaveBeenCalledExactlyOnceWith('teyvat', 1, LONG_HAIR.id, false);
		expect(undone?.deletedTagId).toBeUndefined();
		expect(ofImage).not.toHaveBeenCalled();
	});

	it("doesn't load suggestions for an image with none", async () => {
		const { edits, ofImage } = setUp({ created: true });
		await edits.tag('long_hair');

		expect((await edits.undo())?.deletedTagId).toBe(LONG_HAIR.id);
		expect(ofImage).not.toHaveBeenCalled();
	});

	it('still undoes the tag when the suggestions fail to load again', async () => {
		const { edits, details, ofImage } = setUp({ created: true, suggestions: suggesting(LONG_HAIR.id) });
		ofImage.mockRejectedValue(new Error('lost'));
		await edits.tag('long_hair');

		expect((await edits.undo())?.deletedTagId).toBe(LONG_HAIR.id);
		expect(details()?.tags).toEqual([]);
		expect(edits.error()).toBeNull();
	});
});
