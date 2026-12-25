import { DOCUMENT } from '@angular/common';
import { inject } from '@angular/core';
import { injectAfterRender } from './after-render';

export function focusLost(document: Document): boolean {
	const active = document.activeElement;
	return active === null || active === document.body;
}

export function injectRefocusIfLost(): (refocus: () => void) => void {
	const document = inject(DOCUMENT);
	const afterRender = injectAfterRender();
	return (refocus) =>
		afterRender(() => {
			if (focusLost(document)) refocus();
		});
}
