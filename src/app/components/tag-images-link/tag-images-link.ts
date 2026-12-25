import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Tag } from '@app/models/tag';
import { CountPipe } from '@app/shared/count-pipe';
import { searchTermFor } from '@app/shared/search';

@Component({
	selector: 'kura-tag-images-link',
	imports: [CountPipe, RouterLink],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'shrink-0 text-muted-foreground' },
	template: `
		@if (tag().count > 0) {
			<a
				class="rounded-sm outline-none hover:text-foreground hover:underline focus-visible:ring-3 focus-visible:ring-ring/50"
				[routerLink]="['/libraries', libraryId()]"
				[queryParams]="{ q: search() }"
				[attr.aria-label]="(tag().count | count: 'image') + ' tagged ' + tag().name"
			>{{ tag().count | count: 'image' }}</a>
		} @else {
			{{ tag().count | count: 'image' }}
		}
	`,
})
export class TagImagesLink {
	readonly libraryId = input.required<string>();
	readonly tag = input.required<Tag>();

	protected readonly search = computed(() => searchTermFor(this.tag().name));
}
