export type MediaType = 'image' | 'animation' | 'video';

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
	dateAdded: string;
	modified: string;
	fileName: string;
	fileCount: number;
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
	previous: LibraryImage | null;
	next: LibraryImage | null;
}
