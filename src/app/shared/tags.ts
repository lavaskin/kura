import { Rating } from '@app/models/library-image';
import { TagCategory } from '@app/models/tag';

export const TAG_CATEGORIES = ['artist', 'series', 'character', 'general', 'meta'] as const satisfies readonly TagCategory[];

export const CATEGORY_LABELS: Record<TagCategory, string> = {
	artist: 'Artist',
	series: 'Series',
	character: 'Character',
	general: 'General',
	meta: 'Meta',
};

export const CATEGORY_CHOICES = TAG_CATEGORIES.map((value) => ({ value, label: CATEGORY_LABELS[value] }));

export const CATEGORY_COLOURS: Record<TagCategory, string> = {
	artist: 'text-tag-artist',
	series: 'text-tag-series',
	character: 'text-tag-character',
	general: 'text-tag-general',
	meta: 'text-tag-meta',
};

export const RATINGS = ['general', 'sensitive', 'questionable', 'explicit'] as const satisfies readonly Rating[];

export const RATING_LABELS: Record<Rating, string> = {
	unrated: 'Unrated',
	general: 'General',
	sensitive: 'Sensitive',
	questionable: 'Questionable',
	explicit: 'Explicit',
};

export const RATING_KEYS: Readonly<Record<string, Rating>> = {
	'0': 'unrated',
	'1': 'general',
	'2': 'sensitive',
	'3': 'questionable',
	'4': 'explicit',
};
