import { LibraryImage } from '@app/models/library-image';

export function tileIds(image: LibraryImage): number[] {
	return image.set?.ids ?? [image.id];
}
