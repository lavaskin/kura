import { ImageSuggestions } from '@app/models/suggestion';
import { ImageTag, SelectedTag } from '@app/models/tag';

export type MediaType = 'image' | 'animation' | 'video';
export type Rating = 'unrated' | 'general' | 'sensitive' | 'questionable' | 'explicit';

export interface FoldedImage {
	id: number;
	sha256: string;
	fileName: string;
}

export interface FoldedSet {
	id: number;
	images: FoldedImage[];
	hiddenIds: number[];
}

export interface ImageSet {
	id: number;
	images: LibraryImage[];
}

export interface RemovedFromSet {
	images: LibraryImage[];
	endedSets: number[];
}

export interface LibraryImage {
	id: number;
	sha256: string;
	md5: string;
	size: number;
	width: number;
	height: number;
	mediaType: MediaType;
	durationSeconds: number | null;
	archived: boolean;
	deletedBefore: boolean;
	rating: Rating;
	dateAdded: string;
	modified: string;
	fileName: string;
	fileCount: number;
	tagCount: number;
	set: FoldedSet | null;
}

export interface ImagePage {
	images: LibraryImage[];
	next: string | null;
}

export interface ImageFile {
	id: number;
	path: string;
	missing: boolean;
}

export interface ImageDetails {
	image: LibraryImage;
	files: ImageFile[];
	tags: ImageTag[];
	suggestions: ImageSuggestions;
	previous: LibraryImage | null;
	next: LibraryImage | null;
	remaining: number | null;
	set: ImageSet | null;
	similarCount: number;
	source: string | null;
}

export interface Restored {
	warning: string | null;
}

export interface DeletedImages {
	ids: number[];
	warning: string | null;
	endedSets: number[];
}

export interface ImageFilter {
	media: MediaType[];
	archived: boolean | null;
	search: string | null;
	safe: boolean;
}

export type ImageChoice = { ids: number[] } | { matching: ImageFilter; through: number };

export interface ImagesChange {
	archived?: boolean;
	rating?: Rating;
}

export interface ImagesBefore {
	ids: number[];
	archived: boolean | null;
	rating: Rating | null;
}

export interface ChangedImages {
	before: ImagesBefore[];
}

export interface RatingCount {
	rating: Rating;
	count: number;
}

export interface SelectedImages {
	count: number;
	inbox: number;
	archived: number;
	files: number;
	ratings: RatingCount[];
	tags: SelectedTag[];
	inSet: number;
	sets: number;
}
