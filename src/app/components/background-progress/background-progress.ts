import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { BackgroundWork } from '@app/shared/background-work';
import { HlmProgressImports } from '@spartan-ng/helm/progress';

@Component({
	selector: 'kura-background-progress',
	imports: [DecimalPipe, HlmProgressImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex items-center gap-3' },
	template: `
		@let current = work();
		<span class="text-xs text-muted-foreground">{{ current.doing }} {{ current.done | number }} of {{ current.total | number }} {{ current.things }}</span>
		<hlm-progress class="w-32" [value]="current.done" [max]="current.total" [attr.aria-label]="current.name">
			<hlm-progress-indicator />
		</hlm-progress>
	`,
})
export class BackgroundProgress {
	readonly work = input.required<BackgroundWork>();
}
