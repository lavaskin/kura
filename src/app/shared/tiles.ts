import { FoldedImage, LibraryImage } from '@app/models/library-image';

export function tileImages(tile: LibraryImage): readonly FoldedImage[] {
	return tile.set?.images ?? [tile];
}

export function tileIds(tile: LibraryImage): number[] {
	return tileImages(tile).map((image) => image.id);
}
