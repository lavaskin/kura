import { DOCUMENT } from '@angular/common';
import { afterNextRender, DestroyRef, inject, Injector } from '@angular/core';

export function focusLost(document: Document): boolean {
	const active = document.activeElement;
	return active === null || active === document.body;
}

export function injectRefocusIfLost(): (refocus: () => void) => void {
	const document = inject(DOCUMENT);
	const injector = inject(Injector);
	const destroyRef = inject(DestroyRef);
	return (refocus) => {
		if (destroyRef.destroyed) return;
		afterNextRender(
			() => {
				if (focusLost(document)) refocus();
			},
			{ injector },
		);
	};
}
