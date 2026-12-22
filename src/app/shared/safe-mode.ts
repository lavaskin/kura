import { effect, Injectable, signal } from '@angular/core';
import { Library } from '@app/models/library';
import { Rating } from '@app/models/library-image';

const STORAGE_KEY = 'kura.safeMode';

export function hiddenBySafeMode(rating: Rating): boolean {
	return rating === 'questionable' || rating === 'explicit';
}

@Injectable({ providedIn: 'root' })
export class SafeMode {
	readonly on = signal(localStorage.getItem(STORAGE_KEY) !== 'off');

	constructor() {
		effect(() => localStorage.setItem(STORAGE_KEY, this.on() ? 'on' : 'off'));
	}

	appliesTo(library: Library | null | undefined): boolean {
		return this.on() && library?.ratings === true;
	}
}
