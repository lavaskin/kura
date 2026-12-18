import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { NgIcon } from '@ng-icons/core';
import { HlmEmptyImports } from '@spartan-ng/helm/empty';

@Component({
	selector: 'kura-empty-state',
	imports: [NgIcon, HlmEmptyImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-1 items-center justify-center p-6' },
	template: `
		<hlm-empty>
			<hlm-empty-header>
				<hlm-empty-media variant="icon">
					<ng-icon [name]="icon()" aria-hidden="true" />
				</hlm-empty-media>
				@if (level() === 1) {
					<h1 hlmEmptyTitle>{{ title() }}</h1>
				} @else {
					<h2 hlmEmptyTitle>{{ title() }}</h2>
				}
				<p hlmEmptyDescription>{{ description() }}</p>
			</hlm-empty-header>
			<hlm-empty-content>
				<ng-content />
			</hlm-empty-content>
		</hlm-empty>
	`,
})
export class EmptyState {
	readonly icon = input.required<string>();
	readonly title = input.required<string>();
	readonly description = input.required<string>();
	readonly level = input<1 | 2>(1);
}
