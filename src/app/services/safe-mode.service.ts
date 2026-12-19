import { effect, Injectable, signal } from '@angular/core';

const STORAGE_KEY = 'kura.safeMode';

@Injectable({ providedIn: 'root' })
export class SafeModeService {
	readonly on = signal(localStorage.getItem(STORAGE_KEY) !== 'off');

	constructor() {
		effect(() => localStorage.setItem(STORAGE_KEY, this.on() ? 'on' : 'off'));
	}
}
