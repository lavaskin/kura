import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { Indexing } from '@app/models/library';
import { HlmProgressImports } from '@spartan-ng/helm/progress';

@Component({
	selector: 'kura-indexing-progress',
	imports: [DecimalPipe, HlmProgressImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex items-center gap-3' },
	template: `
		<span class="text-xs text-muted-foreground">
			{{ indexing().paused ? 'Indexing paused at' : 'Indexing' }} {{ indexing().done | number }} of {{ indexing().found | number }} files
		</span>
		<hlm-progress class="w-32" [value]="indexing().done" [max]="indexing().found" aria-label="Indexing">
			<hlm-progress-indicator />
		</hlm-progress>
	`,
})
export class IndexingProgress {
	readonly indexing = input.required<Indexing>();
}
