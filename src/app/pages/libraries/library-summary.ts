import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { BackgroundFailure } from '@app/components/background-failure/background-failure';
import { BackgroundProgress } from '@app/components/background-progress/background-progress';
import { Library } from '@app/models/library';
import { backgroundFailures, importingWork, indexingWork, lookUpWork, tidyingWork } from '@app/shared/background-work';
import { CountPipe } from '@app/shared/count-pipe';

@Component({
	selector: 'kura-library-summary',
	imports: [CountPipe, BackgroundFailure, BackgroundProgress],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex shrink-0 items-center' },
	template: `
		@let current = library();
		@if (current.state === 'unavailable') {
			<span class="text-xs text-destructive">{{ current.error }}</span>
		} @else if (indexing() || importing() || tidying() || lookingUp() || failures().length > 0) {
			<div class="flex flex-col items-end gap-1 max-md:w-full max-md:items-stretch">
				@if (indexing(); as work) {
					<kura-background-progress [work]="work" />
				}
				@if (importing(); as work) {
					<kura-background-progress [work]="work" />
				}
				@if (tidying(); as work) {
					<kura-background-progress [work]="work" />
				}
				@if (lookingUp(); as work) {
					<kura-background-progress [work]="work" />
				}
				@for (failure of failures(); track failure.work) {
					<kura-background-failure [failure]="failure" />
				}
			</div>
		} @else {
			<span class="text-xs text-muted-foreground">{{ current.imageCount | count: 'image' }}</span>
		}
	`,
})
export class LibrarySummary {
	readonly library = input.required<Library>();

	protected readonly indexing = computed(() => indexingWork([this.library()]));
	protected readonly importing = computed(() => importingWork([this.library()]));
	protected readonly tidying = computed(() => tidyingWork([this.library()]));
	protected readonly lookingUp = computed(() => lookUpWork([this.library()]));
	protected readonly failures = computed(() => backgroundFailures([this.library()]));
}
