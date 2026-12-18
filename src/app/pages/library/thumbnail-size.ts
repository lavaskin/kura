import { effect, Injectable, signal } from '@angular/core';

export const THUMBNAIL_SIZES = ['small', 'medium', 'large'] as const;
export type ThumbnailSize = (typeof THUMBNAIL_SIZES)[number];

export const THUMBNAIL_PIXELS: Record<ThumbnailSize, number> = { small: 128, medium: 192, large: 288 };

const STORAGE_KEY = 'kura.thumbnailSize';

function stored(): ThumbnailSize {
	const value = localStorage.getItem(STORAGE_KEY);
	return THUMBNAIL_SIZES.find((size) => size === value) ?? 'medium';
}

@Injectable({ providedIn: 'root' })
export class ThumbnailSizes {
	readonly size = signal<ThumbnailSize>(stored());

	constructor() {
		effect(() => localStorage.setItem(STORAGE_KEY, this.size()));
	}
}
