import { ElementRef, inject, Signal } from '@angular/core';
import { BrnAutocomplete } from '@spartan-ng/brain/autocomplete';

const HIGHLIGHT_KEYS = new Set(['ArrowDown', 'ArrowUp', 'Home', 'End', 'PageDown', 'PageUp']);

export function enterTakesArrowedSuggestion(autocomplete: Signal<BrnAutocomplete<unknown> | undefined>): void {
	const host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
	let arrowedTo: unknown = null;
	const unhighlight = (): void => autocomplete()?.keyManager.setActiveItem(-1);
	const entering = (event: KeyboardEvent): void => {
		if (event.key !== 'Enter') return;
		const active = autocomplete()?.keyManager.activeItem;
		if (!active || active !== arrowedTo || !autocomplete()?.items().includes(active)) unhighlight();
		arrowedTo = null;
	};
	const arrowed = (event: KeyboardEvent): void => {
		if (HIGHLIGHT_KEYS.has(event.key)) arrowedTo = autocomplete()?.keyManager.activeItem ?? null;
	};
	const typed = (): void => {
		arrowedTo = null;
		unhighlight();
	};
	host.addEventListener('keydown', entering, { capture: true });
	host.addEventListener('keydown', arrowed);
	host.addEventListener('input', typed, { capture: true });
}
