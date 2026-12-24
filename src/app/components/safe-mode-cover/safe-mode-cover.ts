import { ChangeDetectionStrategy, Component } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideEyeOff } from '@ng-icons/lucide';

@Component({
	selector: 'kura-safe-mode-cover',
	imports: [NgIcon],
	providers: [provideIcons({ lucideEyeOff })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: {
		class: 'pointer-events-none absolute inset-0 flex items-center justify-center bg-background/40 text-foreground',
		'aria-hidden': 'true',
	},
	template: `<ng-icon name="lucideEyeOff" class="text-sm" />`,
})
export class SafeModeCover {}
