import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { BackgroundProgress } from '@app/components/background-progress/background-progress';
import { Library } from '@app/models/library';
import { CountPipe } from '@app/shared/count-pipe';

@Component({
	selector: 'kura-library-summary',
	imports: [CountPipe, BackgroundProgress],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex shrink-0 items-center' },
	template: `
		@let current = library();
		@if (current.state === 'unavailable') {
			<span class="text-xs text-destructive">{{ current.error }}</span>
		} @else if (current.indexing; as indexing) {
			<kura-background-progress
				work="Indexing"
				things="files"
				[doing]="indexing.paused ? 'Indexing paused at' : 'Indexing'"
				[done]="indexing.done"
				[total]="indexing.found"
			/>
		} @else if (current.importing; as importing) {
			<kura-background-progress
				work="Importing from folders"
				doing="Importing from folders:"
				things="images"
				[done]="importing.done"
				[total]="importing.images"
			/>
		} @else {
			<span class="text-xs text-muted-foreground">{{ current.imageCount | count: 'image' }}</span>
		}
	`,
})
export class LibrarySummary {
	readonly library = input.required<Library>();
}
