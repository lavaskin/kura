import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, output, viewChild } from '@angular/core';
import { TagField } from '@app/components/tag-field/tag-field';
import { TagLink } from '@app/components/tag-link/tag-link';
import { Rating } from '@app/models/library-image';
import { ImageTag } from '@app/models/tag';
import { CategoriesService } from '@app/services/categories.service';
import { BrowseQuery } from '@app/shared/browse-query';
import { RATING_LABELS, RATINGS } from '@app/shared/tags';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideLink, lucideX } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';

@Component({
	selector: 'kura-tag-editor',
	imports: [DecimalPipe, NgIcon, TagField, TagLink, HlmButtonImports, HlmLabelImports, HlmToggleGroupImports, HlmTooltipImports],
	providers: [provideIcons({ lucideLink, lucideX })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-6' },
	templateUrl: './tag-editor.html',
})
export class TagEditor {
	readonly libraryId = input.required<string>();
	readonly browsing = input.required<BrowseQuery>();
	readonly tags = input.required<readonly ImageTag[]>();
	readonly rating = input.required<Rating>();
	readonly ratings = input.required<boolean>();
	readonly error = input<string | null>(null);
	readonly added = output<string>();
	readonly removed = output<ImageTag>();
	readonly removeLast = output<void>();
	readonly undo = output<void>();
	readonly left = output<void>();
	readonly rated = output<Rating>();

	private readonly field = viewChild.required(TagField);
	private readonly categories = inject(CategoriesService);

	protected readonly choices = RATINGS;
	protected readonly ratingLabels = RATING_LABELS;
	protected readonly groups = computed(() => {
		const categories = this.categories.of(this.libraryId());
		const groups: { categoryId: number; label: string; tags: ImageTag[] }[] = [];
		for (const tag of this.tags()) {
			const last = groups.at(-1);
			if (last?.categoryId === tag.categoryId) {
				last.tags.push(tag);
			} else {
				groups.push({ categoryId: tag.categoryId, label: categories.label(tag.categoryId), tags: [tag] });
			}
		}
		return groups;
	});

	focus(): void {
		this.field().focus();
	}

	protected rate(rating: Rating | Rating[] | null | undefined): void {
		this.rated.emit(typeof rating === 'string' ? rating : 'unrated');
	}
}
