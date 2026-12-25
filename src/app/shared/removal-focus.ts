import { DOCUMENT } from '@angular/common';
import { DestroyRef, Directive, ElementRef, inject, input } from '@angular/core';

function inOrder(elements: Iterable<HTMLElement>): HTMLElement[] {
	return [...elements].sort((a, b) => (a.compareDocumentPosition(b) & Node.DOCUMENT_POSITION_FOLLOWING ? -1 : 1));
}

@Directive({ selector: '[kuraRemovalFocus]' })
export class RemovalFocus {
	readonly fallback = input.required<{ focus(): void } | undefined>({ alias: 'kuraRemovalFocus' });

	private readonly document = inject(DOCUMENT);
	private readonly controls = new Set<HTMLElement>();

	register(control: HTMLElement): () => void {
		this.controls.add(control);
		return () => this.controls.delete(control);
	}

	handles(element: Element): boolean {
		return element instanceof HTMLElement && this.controls.has(element);
	}

	focusLost(): boolean {
		const active = this.document.activeElement;
		return active === null || active === this.document.body;
	}

	refocusFrom(control: HTMLElement): () => void {
		const enabled = [...this.controls].filter((other) => other === control || (other.isConnected && !other.matches(':disabled')));
		const index = inOrder(new Set([...enabled, control])).indexOf(control);
		return () => {
			if (control.isConnected && !control.matches(':disabled')) return control.focus();
			const left = inOrder([...this.controls].filter((other) => other.isConnected && !other.matches(':disabled')));
			(left[index] ?? left.at(-1) ?? this.fallback())?.focus();
		};
	}

	left(event: FocusEvent): void {
		const control = event.target;
		if (!(control instanceof HTMLElement) || event.relatedTarget !== null) return;
		const refocus = this.refocusFrom(control);
		queueMicrotask(() => {
			if (!control.isConnected && this.focusLost()) refocus();
		});
	}
}

@Directive({ selector: '[kuraRemovable]', host: { '(focusout)': 'removals?.left($event)' } })
export class Removable {
	protected readonly removals = inject(RemovalFocus, { optional: true });

	constructor() {
		const unregister = this.removals?.register(inject<ElementRef<HTMLElement>>(ElementRef).nativeElement);
		if (unregister) inject(DestroyRef).onDestroy(unregister);
	}
}

export const RemovalFocusImports = [RemovalFocus, Removable] as const;
