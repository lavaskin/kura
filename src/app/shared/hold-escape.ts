import { DOCUMENT } from '@angular/common';
import { DestroyRef, inject, Signal } from '@angular/core';

export function injectHoldEscapeWhile(busy: Signal<boolean>): void {
	const document = inject(DOCUMENT);
	const hold = (event: KeyboardEvent): void => {
		if (event.key === 'Escape' && busy()) event.preventDefault();
	};
	document.addEventListener('keydown', hold, true);
	inject(DestroyRef).onDestroy(() => document.removeEventListener('keydown', hold, true));
}
