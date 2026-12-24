import { effect, Injectable, signal } from '@angular/core';

export const THUMBNAIL_SIZES = ['small', 'medium', 'large'] as const;
export type ThumbnailSize = (typeof THUMBNAIL_SIZES)[number];

export const THUMBNAIL_PIXELS: Record<ThumbnailSize, number> = { small: 128, medium: 192, large: 288 };

export const PHONE_THUMBNAIL_SIZES = ['small', 'large'] as const;
export type PhoneThumbnailSize = (typeof PHONE_THUMBNAIL_SIZES)[number];

export const PHONE_COLUMNS: Record<PhoneThumbnailSize, { narrow: number; wide: number }> = {
	small: { narrow: 3, wide: 4 },
	large: { narrow: 2, wide: 3 },
};

const STORAGE_KEY = 'kura.thumbnailSize';
const PHONE_STORAGE_KEY = 'kura.phoneThumbnailSize';

function stored(): ThumbnailSize {
	const value = localStorage.getItem(STORAGE_KEY);
	return THUMBNAIL_SIZES.find((size) => size === value) ?? 'medium';
}

function storedOnPhone(): PhoneThumbnailSize {
	const value = localStorage.getItem(PHONE_STORAGE_KEY);
	return PHONE_THUMBNAIL_SIZES.find((size) => size === value) ?? 'small';
}

@Injectable({ providedIn: 'root' })
export class ThumbnailSizes {
	readonly size = signal<ThumbnailSize>(stored());
	readonly phoneSize = signal<PhoneThumbnailSize>(storedOnPhone());

	constructor() {
		effect(() => localStorage.setItem(STORAGE_KEY, this.size()));
		effect(() => localStorage.setItem(PHONE_STORAGE_KEY, this.phoneSize()));
	}
}
