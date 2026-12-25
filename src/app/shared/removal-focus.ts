import { Dialog, DialogRef } from '@angular/cdk/dialog';
import { DOCUMENT } from '@angular/common';
import { afterEveryRender, afterNextRender, AfterRenderRef, DestroyRef, Directive, ElementRef, inject, Injector, input } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';

function inOrder(elements: Iterable<HTMLElement>): HTMLElement[] {
	return [...elements].sort((a, b) => (a.compareDocumentPosition(b) & Node.DOCUMENT_POSITION_FOLLOWING ? -1 : 1));
}

export function focusLost(document: Document): boolean {
	const active = document.activeElement;
	return active === null || active === document.body;
}

@Directive({ selector: '[kuraRemovalFocus]' })
export class RemovalFocus {
	readonly fallback = input.required<{ focus(): void } | undefined>({ alias: 'kuraRemovalFocus' });

	private readonly document = inject(DOCUMENT);
	private readonly dialogs = inject(Dialog);
	private readonly enclosingDialog = inject(DialogRef, { optional: true });
	private readonly injector = inject(Injector);
	private readonly controls = new Set<HTMLElement>();
	private pending: (() => void) | null = null;
	private waiting: AfterRenderRef | null = null;

	constructor() {
		this.dialogs.afterAllClosed.pipe(takeUntilDestroyed()).subscribe(() => {
			const refocus = this.pending;
			this.pending = null;
			if (!refocus) return;
			afterNextRender(
				() => {
					if (this.dialogs.openDialogs.length === 0 && focusLost(this.document)) refocus();
				},
				{ injector: this.injector },
			);
		});
	}

	register(control: HTMLElement): () => void {
		this.controls.add(control);
		return () => this.controls.delete(control);
	}

	handles(element: Element): boolean {
		return element instanceof HTMLElement && this.controls.has(element);
	}

	left(event: FocusEvent): void {
		const control = event.target;
		if (!(control instanceof HTMLElement)) return;
		const top = this.dialogs.openDialogs.at(-1);
		const toDialog =
			top !== undefined &&
			top !== this.enclosingDialog &&
			event.relatedTarget instanceof Node &&
			top.overlayRef.overlayElement.contains(event.relatedTarget);
		if (event.relatedTarget !== null && !toDialog) return;
		const refocus = this.refocusFrom(control);
		if (toDialog) {
			this.pending = refocus;
			return;
		}
		queueMicrotask(() => {
			if (!focusLost(this.document)) return;
			if (!control.isConnected) refocus();
			else if (control.matches(':disabled')) this.refocusOnceSettled(control, refocus);
		});
	}

	private refocusOnceSettled(control: HTMLElement, refocus: () => void): void {
		this.waiting?.destroy();
		const waiting = afterEveryRender(
			() => {
				const lost = focusLost(this.document);
				if (lost && control.isConnected && control.matches(':disabled')) return;
				waiting.destroy();
				if (lost) refocus();
			},
			{ injector: this.injector },
		);
		this.waiting = waiting;
	}

	private refocusFrom(control: HTMLElement): () => void {
		const before = inOrder(new Set([...this.controls, control]));
		const index = before.indexOf(control);
		const nearest = [...before.slice(index + 1), ...before.slice(0, index).reverse()];
		return () => {
			if (control.isConnected && !control.matches(':disabled')) return control.focus();
			const left = inOrder([...this.controls].filter((other) => other.isConnected && !other.matches(':disabled')));
			(nearest.find((other) => left.includes(other)) ?? left[index] ?? left.at(-1) ?? this.fallback())?.focus();
		};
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
