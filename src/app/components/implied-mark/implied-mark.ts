import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideLink } from '@ng-icons/lucide';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';

@Component({
	selector: 'kura-implied-mark',
	imports: [NgIcon, HlmTooltipImports],
	providers: [provideIcons({ lucideLink })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex shrink-0' },
	template: `
		<span
			class="flex size-6 items-center justify-center rounded-md text-xs text-muted-foreground outline-none focus-visible:ring-3 focus-visible:ring-ring/50"
			role="img"
			tabindex="0"
			[attr.aria-label]="label()"
			[hlmTooltip]="label()"
		>
			<ng-icon name="lucideLink" aria-hidden="true" />
		</span>
	`,
})
export class ImpliedMark {
	readonly impliedBy = input.required<readonly string[]>();

	protected readonly label = computed(() => `Implied by ${this.impliedBy().join(', ')}`);
}
