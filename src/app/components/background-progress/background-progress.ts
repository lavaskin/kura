import { DecimalPipe } from '@angular/common';
import { booleanAttribute, ChangeDetectionStrategy, Component, input } from '@angular/core';
import { BackgroundWork } from '@app/shared/background-work';
import { HlmProgressImports } from '@spartan-ng/helm/progress';

@Component({
	selector: 'kura-background-progress',
	imports: [DecimalPipe, HlmProgressImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex min-w-0 items-center gap-3' },
	template: `
		@let current = work();
		<span class="min-w-0 truncate text-xs text-muted-foreground" [class.max-md:sr-only]="short()">
			{{ current.status }} {{ current.done | number }} of {{ current.total | number }} {{ current.unit }}
		</span>
		<span class="flex w-32 shrink-0" [class.max-md:w-12]="short()" [class.max-md:min-w-12]="!short()" [class.max-md:flex-1]="!short()">
			<hlm-progress [value]="current.done" [max]="current.total" [attr.aria-label]="current.name">
				<hlm-progress-indicator />
			</hlm-progress>
		</span>
	`,
})
export class BackgroundProgress {
	readonly work = input.required<BackgroundWork>();
	readonly short = input(false, { transform: booleanAttribute });
}
