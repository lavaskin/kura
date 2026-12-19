import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { BackgroundProgress } from '@app/components/background-progress/background-progress';
import { Library } from '@app/models/library';
import { importingWork, indexingWork } from '@app/shared/background-work';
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
		} @else if (indexing(); as work) {
			<kura-background-progress [work]="work" />
		} @else if (importing(); as work) {
			<kura-background-progress [work]="work" />
		} @else {
			<span class="text-xs text-muted-foreground">{{ current.imageCount | count: 'image' }}</span>
		}
	`,
})
export class LibrarySummary {
	readonly library = input.required<Library>();

	protected readonly indexing = computed(() => indexingWork([this.library().indexing ?? []].flat()));
	protected readonly importing = computed(() => importingWork([this.library().importing ?? []].flat()));
}
