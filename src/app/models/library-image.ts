export type MediaType = 'image' | 'animation' | 'video';

export interface LibraryImage {
	id: number;
	sha256: string;
	md5: string;
	width: number;
	height: number;
	mediaType: MediaType;
	durationSeconds: number | null;
	archived: boolean;
	fileName: string;
}

export interface ImagePage {
	images: LibraryImage[];
	more: boolean;
}
