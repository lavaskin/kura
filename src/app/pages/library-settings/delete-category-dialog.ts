import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { CategoryPicker } from '@app/components/category-picker/category-picker';
import { Category } from '@app/models/category';
import { LibraryCategories } from '@app/services/categories.service';
import { apiErrorMessage } from '@app/shared/api';
import { CountPipe } from '@app/shared/count-pipe';
import { injectHoldOpenWhile } from '@app/shared/hold-open';
import { categoryLabel } from '@app/shared/tags';
import { BRN_ALERT_DIALOG_DEFAULT_OPTIONS } from '@spartan-ng/brain/alert-dialog';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports, HlmDialogService } from '@spartan-ng/helm/dialog';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { firstValueFrom } from 'rxjs';

export type DeleteCategoryResult = { deleted: true } | { error: string } | undefined;

interface DeleteCategoryContext {
	categories: LibraryCategories;
	category: Category;
}

@Component({
	selector: 'kura-delete-category-dialog',
	imports: [CountPipe, CategoryPicker, HlmButtonImports, HlmDialogImports, HlmLabelImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-6' },
	templateUrl: './delete-category-dialog.html',
})
export class DeleteCategoryDialog {
	protected readonly dialog = inject<BrnDialogRef<DeleteCategoryResult>>(BrnDialogRef);
	private readonly context = injectBrnDialogContext<DeleteCategoryContext>();

	protected readonly category = this.context.category;
	protected readonly label = categoryLabel(this.category.name);
	protected readonly others = computed(() => this.context.categories.list().filter((c) => c.id !== this.category.id));
	protected readonly to = signal<number | undefined>(this.context.categories.default()?.id);
	protected readonly deleting = signal(false);

	constructor() {
		injectHoldOpenWhile(this.deleting);
	}

	protected async delete(): Promise<void> {
		const to = this.to();
		if (to === undefined) return;
		this.deleting.set(true);
		try {
			await this.context.categories.delete(this.category.id, to);
			this.dialog.close({ deleted: true });
		} catch (error) {
			this.dialog.close({ error: apiErrorMessage(error) });
		}
	}
}

export function injectDeleteCategory(): (categories: LibraryCategories, category: Category) => Promise<DeleteCategoryResult> {
	const dialogs = inject(HlmDialogService);
	return (categories, category) =>
		firstValueFrom(
			dialogs.open<DeleteCategoryResult, DeleteCategoryContext>(DeleteCategoryDialog, {
				...BRN_ALERT_DIALOG_DEFAULT_OPTIONS,
				context: { categories, category },
				showCloseButton: false,
			}).closed$,
			{ defaultValue: undefined },
		);
}
