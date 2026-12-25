import { DOCUMENT } from '@angular/common';
import { DestroyRef, inject, Signal } from '@angular/core';

const CLICKS = ['click', 'auxclick', 'contextmenu'] as const;

export function injectHoldOpenWhile(busy: Signal<boolean>): void {
	const document = inject(DOCUMENT);
	const holdEscape = (event: KeyboardEvent): void => {
		if (event.key === 'Escape' && busy()) event.preventDefault();
	};
	const holdClick = (event: Event): void => {
		if (!busy()) return;
		event.preventDefault();
		event.stopPropagation();
	};
	document.addEventListener('keydown', holdEscape, true);
	for (const click of CLICKS) document.addEventListener(click, holdClick, true);
	inject(DestroyRef).onDestroy(() => {
		document.removeEventListener('keydown', holdEscape, true);
		for (const click of CLICKS) document.removeEventListener(click, holdClick, true);
	});
}
