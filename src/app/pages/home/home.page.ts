import { ChangeDetectionStrategy, Component } from '@angular/core';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { provideIcons } from '@ng-icons/core';
import { lucideImages } from '@ng-icons/lucide';

@Component({
	selector: 'kura-home-page',
	imports: [EmptyState],
	providers: [provideIcons({ lucideImages })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-1 flex-col' },
	template: `
		<kura-empty-state
			icon="lucideImages"
			title="No libraries yet"
			description="A library is a folder of images. Libraries you add show here."
		/>
	`,
})
export class HomePage {}
