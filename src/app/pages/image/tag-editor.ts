import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input, output, viewChild } from '@angular/core';
import { TagField } from '@app/components/tag-field/tag-field';
import { TagLink } from '@app/components/tag-link/tag-link';
import { Rating } from '@app/models/library-image';
import { ImageTag } from '@app/models/tag';
import { CATEGORY_LABELS, RATING_LABELS, RATINGS, TAG_CATEGORIES } from '@app/shared/tags';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideX } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';

@Component({
	selector: 'kura-tag-editor',
	imports: [DecimalPipe, NgIcon, TagField, TagLink, HlmButtonImports, HlmLabelImports, HlmToggleGroupImports],
	providers: [provideIcons({ lucideX })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-6' },
	templateUrl: './tag-editor.html',
})
export class TagEditor {
	readonly libraryId = input.required<string>();
	readonly tags = input.required<readonly ImageTag[]>();
	readonly rating = input.required<Rating>();
	readonly error = input<string | null>(null);
	readonly added = output<string>();
	readonly removed = output<ImageTag>();
	readonly removeLast = output<void>();
	readonly undo = output<void>();
	readonly left = output<void>();
	readonly rated = output<Rating>();

	private readonly field = viewChild.required(TagField);

	protected readonly categoryLabels = CATEGORY_LABELS;
	protected readonly ratings = RATINGS;
	protected readonly ratingLabels = RATING_LABELS;
	protected readonly groups = computed(() =>
		TAG_CATEGORIES.map((category) => ({ category, tags: this.tags().filter((tag) => tag.category === category) })).filter(
			(group) => group.tags.length > 0,
		),
	);

	focus(): void {
		this.field().focus();
	}

	protected rate(rating: Rating | Rating[] | null | undefined): void {
		this.rated.emit(typeof rating === 'string' ? rating : 'unrated');
	}
}
