import { Directive, ElementRef, inject, output } from '@angular/core';
import { BrnAutocomplete, BrnAutocompleteItem } from '@spartan-ng/brain/autocomplete';

const HIGHLIGHT_KEYS = new Set(['ArrowDown', 'ArrowUp', 'Home', 'End', 'PageDown', 'PageUp']);

@Directive({ selector: 'hlm-autocomplete[typedEnter]' })
export class TypedEnter {
	readonly typedEnter = output<void>();

	private readonly autocomplete = inject<BrnAutocomplete<unknown>>(BrnAutocomplete);
	private arrowedTo: BrnAutocompleteItem<unknown> | null = null;
	private takingSuggestion = false;

	constructor() {
		const host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
		host.addEventListener('keydown', (event) => this.beforeAutocomplete(event), { capture: true });
		host.addEventListener('keydown', (event) => this.afterAutocomplete(event));
		host.addEventListener('input', () => this.typed(), { capture: true });
	}

	private beforeAutocomplete(event: KeyboardEvent): void {
		if (event.key !== 'Enter') return;
		const active = this.autocomplete.keyManager.activeItem;
		this.takingSuggestion =
			this.autocomplete.isExpanded() && active !== null && active === this.arrowedTo && this.autocomplete.items().includes(active);
		if (!this.takingSuggestion) this.unhighlight();
		this.arrowedTo = null;
	}

	private afterAutocomplete(event: KeyboardEvent): void {
		if (event.key === 'Enter') {
			if (!this.takingSuggestion) this.typedEnter.emit();
		} else if (event.defaultPrevented && HIGHLIGHT_KEYS.has(event.key)) {
			this.arrowedTo = this.autocomplete.keyManager.activeItem;
		}
	}

	private typed(): void {
		this.arrowedTo = null;
		this.unhighlight();
	}

	private unhighlight(): void {
		this.autocomplete.keyManager.setActiveItem(-1);
	}
}
