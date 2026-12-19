import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { CountPipe } from '@app/shared/count-pipe';

@Component({
	selector: 'kura-selection-actions',
	imports: [CountPipe],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex items-center gap-4' },
	template: `
		<span class="text-sm font-semibold">{{ selected() | count: noun() }} selected</span>
		<div class="flex items-center gap-2">
			<ng-content />
		</div>
	`,
})
export class SelectionActions {
	readonly selected = input.required<number>();
	readonly noun = input.required<string>();
}
