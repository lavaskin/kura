import { effect, Injectable, signal } from '@angular/core';
import { Library } from '@app/models/library';
import { Rating } from '@app/models/library-image';

const STORAGE_KEY = 'kura.safeMode';

export function safeModeHides(rating: Rating): boolean {
	return rating === 'questionable' || rating === 'explicit';
}

export function hiddenName(name: string, hidden: boolean): string {
	return hidden ? `${name}, hidden by safe mode` : name;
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
