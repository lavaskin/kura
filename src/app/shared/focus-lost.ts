import { DOCUMENT } from '@angular/common';
import { afterNextRender, inject, Injector } from '@angular/core';

export function focusLost(document: Document): boolean {
	const active = document.activeElement;
	return active === null || active === document.body;
}

export function injectRefocusIfLost(): (refocus: () => void) => void {
	const document = inject(DOCUMENT);
	const injector = inject(Injector);
	return (refocus) => {
		afterNextRender(
			() => {
				if (focusLost(document)) refocus();
			},
			{ injector },
		);
	};
}
