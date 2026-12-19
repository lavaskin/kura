import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { FolderGives } from '@app/models/folder';
import { CategoriesService } from '@app/services/categories.service';
import { ratingsLabel } from '@app/shared/tags';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';

@Component({
	selector: 'kura-folder-summary',
	imports: [HlmBadgeImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex min-w-0 flex-wrap items-center gap-x-3 gap-y-1' },
	template: `
		@for (tag of gives().tags; track tag.name) {
			<span class="flex items-center gap-1">
				<span class="break-all" [class]="categories().colour(tag.categoryId)">{{ tag.name }}</span>
				@if (tag.id === null) {
					<span class="text-xs text-muted-foreground">new</span>
				}
			</span>
		}
		@if (ratings()) {
			<span hlmBadge variant="outline">{{ ratings() }}</span>
		}
		@if (gives().inbox) {
			<span hlmBadge variant="secondary">Inbox</span>
		}
	`,
})
export class FolderSummary {
	readonly libraryId = input.required<string>();
	readonly gives = input.required<FolderGives>();

	private readonly categoriesService = inject(CategoriesService);
	protected readonly categories = computed(() => this.categoriesService.of(this.libraryId()));
	protected readonly ratings = computed(() => ratingsLabel(this.gives().ratings));
}
