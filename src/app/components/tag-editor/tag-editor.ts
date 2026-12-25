import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, output, viewChild } from '@angular/core';
import { CategoryTagsImports } from '@app/components/category-tags/category-tags';
import { RatingPicker } from '@app/components/rating-picker/rating-picker';
import { LeftOutTag, TagField } from '@app/components/tag-field/tag-field';
import { Rating } from '@app/models/library-image';
import { ImageTag } from '@app/models/tag';
import { CategoriesService } from '@app/services/categories.service';
import { SessionService } from '@app/services/session.service';
import { BrowseQuery } from '@app/shared/browse-query';
import { comesOff, RATING_LABELS, tagGroups } from '@app/shared/tags';
import { HlmLabelImports } from '@spartan-ng/helm/label';

@Component({
	selector: 'kura-tag-editor',
	imports: [DecimalPipe, CategoryTagsImports, RatingPicker, TagField, HlmLabelImports],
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
	readonly ratingPressed = output<Rating>();

	private readonly field = viewChild(TagField);
	private readonly categories = inject(CategoriesService);
	protected readonly thisPc = inject(SessionService).thisPc;

	protected readonly groups = computed(() => {
		const categories = this.categories.of(this.libraryId());
		return tagGroups(this.tags(), (categoryId) => categories.label(categoryId));
	});

	protected readonly comesOff = comesOff;
	protected readonly ratingLabels = RATING_LABELS;
	protected readonly fieldFocus = { focus: (): void => this.focus() };

	protected readonly onThisImage = (tag: LeftOutTag): string => `${tag.name} is on this image already.`;

	focus(): void {
		this.field()?.focus();
	}
}
