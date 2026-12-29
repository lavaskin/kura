import { ImageSuggestions, SuggestedTag } from '@app/models/suggestion';
import { existingSuggestions } from './suggestions';

const SMILE: SuggestedTag = { id: 1, name: 'smile', categoryId: 1, tagId: 7 };
const LONG_HAIR: SuggestedTag = { id: 2, name: 'long_hair', categoryId: 1, tagId: null };

function waiting(tags: SuggestedTag[], rating: ImageSuggestions['rating'] = null): ImageSuggestions {
	return { postId: 1, rating, tags };
}

describe('existingSuggestions', () => {
	it('chooses the tags the library has, and the rating when one is waiting', () => {
		expect(existingSuggestions(waiting([SMILE, LONG_HAIR], 'general'))).toEqual({ suggestions: [SMILE.id], rating: true });
		expect(existingSuggestions(waiting([SMILE, LONG_HAIR]))).toEqual({ suggestions: [SMILE.id], rating: false });
		expect(existingSuggestions(waiting([LONG_HAIR], 'general'))).toEqual({ suggestions: [], rating: true });
	});

	it('chooses nothing when only new tags are waiting', () => {
		expect(existingSuggestions(waiting([LONG_HAIR]))).toEqual({ suggestions: [], rating: false });
	});
});
