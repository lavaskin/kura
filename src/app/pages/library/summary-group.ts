import { booleanAttribute, ChangeDetectionStrategy, Component, input } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideChevronRight } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCollapsible, HlmCollapsibleContent, HlmCollapsibleTrigger } from '@spartan-ng/helm/collapsible';

@Component({
	selector: 'kura-summary-group',
	imports: [NgIcon, HlmButtonImports, HlmCollapsibleContent, HlmCollapsibleTrigger],
	providers: [provideIcons({ lucideChevronRight })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	hostDirectives: [HlmCollapsible],
	host: { class: 'flex flex-col gap-1' },
	template: `
		<button hlmCollapsibleTrigger hlmBtn class="group -ml-2.5 self-start" variant="ghost" size="sm" type="button">
			<ng-icon name="lucideChevronRight" class="transition-transform group-aria-expanded:rotate-90" aria-hidden="true" />
			<ng-content select="[summaryTitle]" />
		</button>
		<ul hlmCollapsibleContent class="flex flex-col pl-5 text-sm text-muted-foreground" [class.gap-2]="spaced()" [attr.aria-label]="label()">
			<ng-content />
		</ul>
	`,
})
export class SummaryGroup {
	readonly label = input.required<string>();
	readonly spaced = input(false, { transform: booleanAttribute });
}
