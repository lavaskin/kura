import { DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { Router } from '@angular/router';
import { injectTidyDialog } from '@app/pages/library-settings/tidy-dialog';
import { LibrariesService } from '@app/services/libraries.service';
import { apiErrorMessage } from '@app/shared/api';
import { BackgroundFailure as Failure } from '@app/shared/background-work';
import { HlmButtonImports } from '@spartan-ng/helm/button';

const ACTIONS = { indexing: 'Try again', import: 'Import from folders', tidy: 'Tidy' } as const;

let nextId = 0;

@Component({
	selector: 'kura-background-failure',
	imports: [HlmButtonImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex min-w-0 items-center gap-3' },
	template: `
		@let current = failure();
		<span class="max-w-sm min-w-0 text-xs text-destructive">
			@if (named()) {
				<span class="font-semibold">{{ current.library.name }}:</span>
			}
			{{ retryError() ?? current.error }}
		</span>
		<button
			hlmBtn
			class="shrink-0"
			[id]="id"
			variant="outline"
			size="sm"
			type="button"
			(click)="retry()"
			(focusout)="left($event)"
		>
			{{ action() }}
		</button>
	`,
})
export class BackgroundFailure {
	readonly failure = input.required<Failure>();
	readonly named = input(false);
	readonly focusAfter = input.required<string>();

	private readonly libraries = inject(LibrariesService);
	private readonly router = inject(Router);
	private readonly openTidy = injectTidyDialog();
	private readonly document = inject(DOCUMENT);

	protected readonly id = `background-failure-${nextId++}`;
	protected readonly action = computed(() => ACTIONS[this.failure().work]);
	protected readonly pending = signal(false);
	protected readonly retryError = signal<string | null>(null);

	protected async retry(): Promise<void> {
		const { library, work } = this.failure();
		if (work === 'import') {
			await this.router.navigate(['/libraries', library.id, 'import']);
		} else if (work === 'tidy') {
			this.openTidy(library.id, `#${this.id}, ${this.focusAfter()}`);
		} else if (!this.pending()) {
			this.pending.set(true);
			this.retryError.set(null);
			try {
				await this.libraries.retryIndexing(library.id);
			} catch (error) {
				this.retryError.set(apiErrorMessage(error));
			} finally {
				this.pending.set(false);
			}
		}
	}

	protected left(event: FocusEvent): void {
		const button = event.target;
		if (event.relatedTarget !== null || !(button instanceof HTMLElement)) return;
		queueMicrotask(() => {
			if (button.isConnected || this.document.activeElement !== this.document.body) return;
			const after = this.document.querySelector(this.focusAfter());
			if (after instanceof HTMLElement) after.focus();
		});
	}
}
