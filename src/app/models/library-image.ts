import { ImageTag } from '@app/models/tag';

export type MediaType = 'image' | 'animation' | 'video';
export type Rating = 'unrated' | 'general' | 'sensitive' | 'questionable' | 'explicit';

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
	previous: LibraryImage | null;
	next: LibraryImage | null;
	remaining: number | null;
}

export interface Restored {
	warning: string | null;
}
