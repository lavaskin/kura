import { ImageDetails } from '@app/models/library-image';
import { ImageSuggestions, SuggestedTag, SuggestionChoice } from '@app/models/suggestion';

export function waitingSuggestions({ image, tags, suggestions }: ImageDetails): ImageSuggestions {
	const has = (suggested: SuggestedTag): boolean => tags.some((tag) => tag.id === suggested.tagId || tag.name === suggested.name);
	return {
		...suggestions,
		rating: image.rating === 'unrated' ? suggestions.rating : null,
		tags: suggestions.tags.filter((suggested) => !has(suggested)),
	};
}

export function everySuggestion(waiting: ImageSuggestions): SuggestionChoice {
	return { suggestions: waiting.tags.map((tag) => tag.id), rating: waiting.rating !== null };
}

export function existingSuggestions(waiting: ImageSuggestions): SuggestionChoice {
	return everySuggestion({ ...waiting, tags: waiting.tags.filter((tag) => tag.tagId !== null) });
}

export function anySuggestions(waiting: ImageSuggestions): boolean {
	return waiting.tags.length > 0 || waiting.rating !== null;
}
