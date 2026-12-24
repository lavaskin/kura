import { ChangeDetectionStrategy, Component, computed, inject, input, output } from '@angular/core';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { apiErrorMessage } from '@app/shared/api';
import { PhoneWidth } from '@app/shared/phone-width';
import { provideIcons } from '@ng-icons/core';
import { lucideTriangleAlert } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';

@Component({
	selector: 'kura-load-error',
	imports: [EmptyState, HlmButtonImports],
	providers: [provideIcons({ lucideTriangleAlert })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-1 flex-col' },
	template: `
		<kura-empty-state icon="lucideTriangleAlert" [title]="title()" [description]="message()" [level]="level()">
			<button hlmBtn variant="outline" [size]="buttonSize('default')" type="button" (click)="retry.emit()">Try again</button>
		</kura-empty-state>
	`,
})
export class LoadError {
	readonly title = input.required<string>();
	readonly error = input.required<unknown>();
	readonly level = input<1 | 2>(1);
	readonly retry = output<void>();

	protected readonly message = computed(() => apiErrorMessage(this.error()));
	protected readonly buttonSize = inject(PhoneWidth).buttonSize;
}
