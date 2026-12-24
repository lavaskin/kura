import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { provideIcons } from '@ng-icons/core';
import { lucideMonitor } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';

@Component({
	selector: 'kura-pc-only-page',
	imports: [EmptyState, RouterLink, HlmButtonImports],
	providers: [provideIcons({ lucideMonitor })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-1 flex-col' },
	template: `
		<kura-empty-state
			icon="lucideMonitor"
			title="Open this on the PC kura runs on"
			description="Other devices can view kura's libraries, but changing them is done on the PC."
		>
			<a hlmBtn variant="outline" [routerLink]="['/libraries', id()]">Back to the grid</a>
		</kura-empty-state>
	`,
})
export class PcOnlyPage {
	readonly id = input.required<string>();
}
