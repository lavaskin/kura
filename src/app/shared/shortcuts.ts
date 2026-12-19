import { Dialog } from '@angular/cdk/dialog';
import { DOCUMENT } from '@angular/common';
import { DestroyRef, inject } from '@angular/core';

function isTyping(target: EventTarget | null): boolean {
	return target instanceof HTMLElement && (target.isContentEditable || ['INPUT', 'TEXTAREA', 'SELECT'].includes(target.tagName));
}

function pressesControl(event: KeyboardEvent): boolean {
	return (event.key === 'Enter' || event.key === ' ') && event.target instanceof Element && event.target.matches(':is(button, a[href]):focus-visible');
}

export function onShortcut(handle: (event: KeyboardEvent) => boolean): void {
	const dialogs = inject(Dialog);
	const document = inject(DOCUMENT);
	const listener = (event: KeyboardEvent): void => {
		if (event.defaultPrevented || dialogs.openDialogs.length > 0 || isTyping(event.target) || pressesControl(event)) return;
		if (handle(event)) event.preventDefault();
	};
	document.addEventListener('keydown', listener);
	inject(DestroyRef).onDestroy(() => document.removeEventListener('keydown', listener));
}
