import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { TypedTag } from '@app/models/tag';
import { CategoriesService } from '@app/services/categories.service';

@Component({
	selector: 'kura-typed-tag-name',
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex items-center gap-1' },
	template: `
		<span class="break-all" [class]="colour()">{{ tag().name }}</span>
		@if (tag().id === null) {
			<span class="text-xs text-muted-foreground">new</span>
		}
	`,
})
export class TypedTagName {
	readonly libraryId = input.required<string>();
	readonly tag = input.required<TypedTag>();

	private readonly categoriesService = inject(CategoriesService);
	protected readonly colour = computed(() => {
		const categoryId = this.tag().categoryId;
		return categoryId === null ? '' : this.categoriesService.of(this.libraryId()).colour(categoryId);
	});
}
