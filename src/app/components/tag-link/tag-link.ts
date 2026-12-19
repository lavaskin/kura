import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Tag } from '@app/models/tag';
import { CategoriesService } from '@app/services/categories.service';
import { COLOUR_TEXT } from '@app/shared/tags';

@Component({
	selector: 'kura-tag-link',
	imports: [RouterLink],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'min-w-0' },
	template: `
		<a
			class="rounded-sm break-all outline-none hover:underline focus-visible:ring-3 focus-visible:ring-ring/50"
			[class]="colour()"
			[routerLink]="['/libraries', libraryId(), 'tags', tag().id]"
		>{{ tag().name }}</a>
	`,
})
export class TagLink {
	readonly libraryId = input.required<string>();
	readonly tag = input.required<Pick<Tag, 'id' | 'name' | 'categoryId'>>();

	private readonly categories = inject(CategoriesService);

	protected readonly colour = computed(() => {
		const category = this.categories.of(this.libraryId()).byId().get(this.tag().categoryId);
		return category ? COLOUR_TEXT[category.colour] : '';
	});
}
