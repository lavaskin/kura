import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Tag } from '@app/models/tag';
import { CategoriesService } from '@app/services/categories.service';
import { SessionService } from '@app/services/session.service';
import { BrowseQuery, browseQueryParams, DEFAULT_QUERY, withSearch } from '@app/shared/browse-query';
import { PhoneWidth } from '@app/shared/phone-width';
import { searchTermFor } from '@app/shared/search';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucidePencil } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';

@Component({
	selector: 'kura-tag-link',
	imports: [RouterLink, NgIcon, HlmButtonImports],
	providers: [provideIcons({ lucidePencil })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex min-w-0 items-center gap-2' },
	template: `
		<a
			class="min-w-0 rounded-sm break-all outline-none hover:underline focus-visible:ring-3 focus-visible:ring-ring/50 max-md:py-2.5"
			[class]="colour()"
			[routerLink]="['/libraries', libraryId()]"
			[queryParams]="search()"
		>{{ tag().name }}</a>
		@if (thisPc()) {
			<a
				hlmBtn
				class="ml-auto"
				variant="ghost"
				[size]="buttonSize('icon-xs')"
				[routerLink]="['/libraries', libraryId(), 'tags', tag().id]"
				[attr.aria-label]="'Edit ' + tag().name"
			>
				<ng-icon name="lucidePencil" aria-hidden="true" />
			</a>
		}
	`,
})
export class TagLink {
	readonly libraryId = input.required<string>();
	readonly tag = input.required<Pick<Tag, 'id' | 'name' | 'categoryId'>>();
	readonly browsing = input<BrowseQuery>(DEFAULT_QUERY);

	private readonly categories = inject(CategoriesService);
	protected readonly thisPc = inject(SessionService).thisPc;
	protected readonly buttonSize = inject(PhoneWidth).buttonSize;

	protected readonly colour = computed(() => this.categories.of(this.libraryId()).colour(this.tag().categoryId));
	protected readonly search = computed(() => browseQueryParams(withSearch(this.browsing(), searchTermFor(this.tag().name))));
}
