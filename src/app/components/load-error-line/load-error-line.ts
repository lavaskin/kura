import { booleanAttribute, ChangeDetectionStrategy, Component, computed, ElementRef, input, output, viewChild } from '@angular/core';
import { apiErrorMessage } from '@app/shared/api';
import { HlmButtonImports } from '@spartan-ng/helm/button';

@Component({
	selector: 'kura-load-error-line',
	imports: [HlmButtonImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex min-w-0 items-center gap-2' },
	template: `
		<p class="min-w-0 text-sm text-destructive" [class.truncate]="shortened()" [title]="shortened() ? message() : ''">
			{{ title() }}. {{ message() }}
		</p>
		<button #button hlmBtn variant="ghost" size="sm" type="button" (click)="retry.emit()">Try again</button>
	`,
})
export class LoadErrorLine {
	readonly title = input.required<string>();
	readonly error = input.required<unknown>();
	readonly shortened = input(false, { transform: booleanAttribute });
	readonly retry = output<void>();

	private readonly button = viewChild.required<ElementRef<HTMLButtonElement>>('button');
	protected readonly message = computed(() => apiErrorMessage(this.error()));

	focus(): void {
		this.button().nativeElement.focus();
	}
}
