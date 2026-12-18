import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { provideIcons } from '@ng-icons/core';
import { lucideMapPinOff } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';

@Component({
	selector: 'kura-not-found-page',
	imports: [EmptyState, RouterLink, HlmButtonImports],
	providers: [provideIcons({ lucideMapPinOff })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-1 flex-col' },
	template: `
		<kura-empty-state icon="lucideMapPinOff" title="Page not found" description="There's no page at this address.">
			<a hlmBtn variant="outline" routerLink="/">Go to libraries</a>
		</kura-empty-state>
	`,
})
export class NotFoundPage {}
