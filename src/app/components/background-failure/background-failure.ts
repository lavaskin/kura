import { booleanAttribute, ChangeDetectionStrategy, Component, computed, ElementRef, inject, input, linkedSignal, signal, viewChild } from '@angular/core';
import { Router } from '@angular/router';
import { injectTidyDialog } from '@app/components/tidy-dialog/tidy-dialog';
import { LibrariesService } from '@app/services/libraries.service';
import { SuggestionsService } from '@app/services/suggestions.service';
import { SessionService } from '@app/services/session.service';
import { apiErrorMessage } from '@app/shared/api';
import { BackgroundFailure as Failure } from '@app/shared/background-work';
import { PhoneWidth } from '@app/shared/phone-width';
import { Removable, RemovalFocus } from '@app/shared/removal-focus';
import { HlmButtonImports } from '@spartan-ng/helm/button';

const ACTIONS = { indexing: 'Try again', import: 'Import from folders', tidy: 'Tidy', lookUp: 'Try again' } as const;

@Component({
	selector: 'kura-background-failure',
	imports: [Removable, HlmButtonImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex min-w-0 items-center gap-3' },
	templateUrl: './background-failure.html',
})
export class BackgroundFailure {
	readonly failure = input.required<Failure>();
	readonly named = input(false);
	readonly short = input(false, { transform: booleanAttribute });

	private readonly libraries = inject(LibrariesService);
	private readonly suggestions = inject(SuggestionsService);
	private readonly router = inject(Router);
	private readonly openTidy = injectTidyDialog();
	private readonly removals = inject(RemovalFocus, { optional: true });
	private readonly button = viewChild<ElementRef<HTMLElement>>('button');
	protected readonly thisPc = inject(SessionService).thisPc;
	protected readonly buttonSize = inject(PhoneWidth).buttonSize;

	protected readonly action = computed(() => ACTIONS[this.failure().work]);
	protected readonly pending = signal(false);
	protected readonly retryError = linkedSignal<string, string | null>({ source: () => this.failure().error, computation: () => null });

	protected async retry(): Promise<void> {
		const { library, work } = this.failure();
		if (work === 'import') {
			await this.router.navigate(['/libraries', library.id, 'import']);
		} else if (work === 'tidy') {
			this.openTidy(library.id, this.restoreFocus());
		} else if (!this.pending()) {
			this.pending.set(true);
			this.retryError.set(null);
			try {
				await (work === 'lookUp' ? this.suggestions.lookUp(library.id) : this.libraries.retryIndexing(library.id));
			} catch (error) {
				this.retryError.set(apiErrorMessage(error));
			} finally {
				this.pending.set(false);
			}
		}
	}

	private restoreFocus(): (() => void) | undefined {
		const removals = this.removals;
		const button = this.button()?.nativeElement;
		if (!removals || !button) return undefined;
		const refocus = removals.refocusFrom(button);
		return () => {
			if (removals.focusLost()) refocus();
		};
	}
}
