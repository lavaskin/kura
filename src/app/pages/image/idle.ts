import { DestroyRef, effect, inject, Signal, signal, untracked } from '@angular/core';

export const IDLE_MS = 3000;

export interface Idle {
	readonly idle: Signal<boolean>;
	wake(): void;
}

export function injectIdle(enabled: Signal<boolean>): Idle {
	const idle = signal(false);
	let timer: ReturnType<typeof setTimeout> | undefined;
	const wake = (): void => {
		clearTimeout(timer);
		idle.set(false);
		if (untracked(enabled)) timer = setTimeout(() => idle.set(true), IDLE_MS);
	};
	effect(() => {
		enabled();
		untracked(wake);
	});
	inject(DestroyRef).onDestroy(() => clearTimeout(timer));
	return { idle: idle.asReadonly(), wake };
}
