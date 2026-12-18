import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { IndexingProgress } from '@app/components/indexing-progress/indexing-progress';
import { Library } from '@app/models/library';

@Component({
	selector: 'kura-library-summary',
	imports: [DecimalPipe, IndexingProgress],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex shrink-0 items-center' },
	template: `
		@let current = library();
		@if (current.state === 'unavailable') {
			<span class="text-xs text-destructive">{{ current.error }}</span>
		} @else if (current.indexing) {
			<kura-indexing-progress [indexing]="current.indexing" />
		} @else {
			<span class="text-xs text-muted-foreground">
				{{ current.imageCount | number }} {{ current.imageCount === 1 ? 'image' : 'images' }}
			</span>
		}
	`,
})
export class LibrarySummary {
	readonly library = input.required<Library>();
}
