import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { HlmProgressImports } from '@spartan-ng/helm/progress';

@Component({
	selector: 'kura-background-progress',
	imports: [DecimalPipe, HlmProgressImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex items-center gap-3' },
	template: `
		<span class="text-xs text-muted-foreground">{{ doing() }} {{ done() | number }} of {{ total() | number }} {{ things() }}</span>
		<hlm-progress class="w-32" [value]="done()" [max]="total()" [attr.aria-label]="work()">
			<hlm-progress-indicator />
		</hlm-progress>
	`,
})
export class BackgroundProgress {
	readonly work = input.required<string>();
	readonly doing = input.required<string>();
	readonly done = input.required<number>();
	readonly total = input.required<number>();
	readonly things = input.required<string>();
}
