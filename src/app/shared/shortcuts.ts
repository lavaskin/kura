import { Dialog } from '@angular/cdk/dialog';
import { DOCUMENT } from '@angular/common';
import { DestroyRef, inject } from '@angular/core';

function isTyping(target: EventTarget | null): boolean {
	return target instanceof HTMLElement && (target.isContentEditable || ['INPUT', 'TEXTAREA', 'SELECT'].includes(target.tagName));
}

function pressesControl(event: KeyboardEvent): boolean {
	return (event.key === 'Enter' || event.key === ' ') && event.target instanceof Element && event.target.matches('button, a[href]');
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

export function injectFocusAfterClick(host: HTMLElement): (event: MouseEvent) => void {
	const dialogs = inject(Dialog);
	return (event) => {
		const button = event.target instanceof Element && event.target.closest('button') !== null;
		if (button && event.detail > 0 && dialogs.openDialogs.length === 0) host.focus();
	};
}

export function videoFocusedByPointer(event: FocusEvent): boolean {
	return event.target instanceof HTMLVideoElement && !event.target.matches(':focus-visible');
}
