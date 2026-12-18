import { Dialog } from '@angular/cdk/dialog';
import { DOCUMENT } from '@angular/common';
import { DestroyRef, inject } from '@angular/core';

function isTyping(target: EventTarget | null): boolean {
	return target instanceof HTMLElement && (target.isContentEditable || ['INPUT', 'TEXTAREA', 'SELECT'].includes(target.tagName));
}

export function onShortcut(handle: (event: KeyboardEvent) => boolean): void {
	const dialogs = inject(Dialog);
	const document = inject(DOCUMENT);
	const listener = (event: KeyboardEvent): void => {
		if (event.defaultPrevented || dialogs.openDialogs.length > 0 || isTyping(event.target)) return;
		if (handle(event)) event.preventDefault();
	};
	document.addEventListener('keydown', listener);
	inject(DestroyRef).onDestroy(() => document.removeEventListener('keydown', listener));
}
