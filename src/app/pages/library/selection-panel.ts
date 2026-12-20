import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { ImpliedMark } from '@app/components/implied-mark/implied-mark';
import { KeyList } from '@app/components/key-list/key-list';
import { LoadError } from '@app/components/load-error/load-error';
import { RatingPicker } from '@app/components/rating-picker/rating-picker';
import { TagField } from '@app/components/tag-field/tag-field';
import { TagLink } from '@app/components/tag-link/tag-link';
import { CategoriesService } from '@app/services/categories.service';
import { CountPipe } from '@app/shared/count-pipe';
import { KeyHint } from '@app/shared/keys';
import { tagGroups } from '@app/shared/tags';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArchive, lucideInbox, lucideListChecks, lucidePlus, lucideSquareDashedMousePointer, lucideTrash2, lucideX } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';
import { GridEdits } from './grid-edits';
import { ImageList } from './image-list';

const KEYS: readonly KeyHint[] = [
	{ keys: 'Ctrl+A', does: 'Select every image loaded' },
	{ keys: 'Esc', does: 'Clear the selection' },
	{ keys: 'Delete', does: 'Delete them' },
	{ keys: 'Ctrl+Z', does: 'Undo the last change' },
];

@Component({
	selector: 'kura-selection-panel',
	imports: [
		CountPipe,
		DecimalPipe,
		NgIcon,
		EmptyState,
		ImpliedMark,
		KeyList,
		LoadError,
		RatingPicker,
		TagField,
		TagLink,
		HlmButtonImports,
		HlmLabelImports,
		HlmSkeletonImports,
		HlmTooltipImports,
	],
	providers: [provideIcons({ lucideArchive, lucideInbox, lucideListChecks, lucidePlus, lucideSquareDashedMousePointer, lucideTrash2, lucideX })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex min-h-0 shrink-0' },
	templateUrl: './selection-panel.html',
})
export class SelectionPanel {
	protected readonly list = inject(ImageList);
	protected readonly edits = inject(GridEdits);
	private readonly categories = inject(CategoriesService);

	protected readonly keys = KEYS;
	protected readonly placeholders = [0, 1, 2];
	protected readonly libraryId = computed(() => this.list.libraryId() ?? '');
	protected readonly ratings = computed(() => this.list.library()?.ratings === true);
	protected readonly selected = this.edits.selected;
	protected readonly groups = computed(() => {
		const categories = this.categories.of(this.libraryId());
		return tagGroups(this.selected()?.tags ?? [], (categoryId) => categories.label(categoryId));
	});
}
