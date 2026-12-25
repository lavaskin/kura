import { Rating } from '@app/models/library-image';
import { ImageTag } from '@app/models/tag';

export interface SuggestedTag {
	id: number;
	name: string;
	categoryId: number;
	tagId: number | null;
}

export interface ImageSuggestions {
	postId: number | null;
	rating: Rating | null;
	tags: SuggestedTag[];
}

export interface SuggestionChoice {
	suggestions: number[];
	rating: boolean;
}

export interface AcceptedSuggestions {
	given: number[];
	created: number[];
	rating: Rating;
	tags: ImageTag[];
	suggestions: ImageSuggestions;
}

export interface UndoSuggestions {
	given: number[];
	created: number[];
	rating: Rating | null;
}

export interface UndoneSuggestions {
	rating: Rating;
	tags: ImageTag[];
	suggestions: ImageSuggestions;
}
