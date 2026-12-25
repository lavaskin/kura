import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { CategoryPicker } from '@app/components/category-picker/category-picker';
import { Category } from '@app/models/category';
import { LibraryCategories } from '@app/services/categories.service';
import { CountPipe } from '@app/shared/count-pipe';
import { injectDialogRequest, injectRequestDialog } from '@app/shared/dialog-request';
import { categoryLabel } from '@app/shared/tags';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports } from '@spartan-ng/helm/dialog';
import { HlmLabelImports } from '@spartan-ng/helm/label';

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
	private readonly request = injectDialogRequest<DeleteCategoryResult>();

	protected readonly category = this.context.category;
	protected readonly label = categoryLabel(this.category.name);
	protected readonly others = computed(() => this.context.categories.list().filter((c) => c.id !== this.category.id));
	protected readonly to = signal<number | undefined>(this.context.categories.default()?.id);
	protected readonly deleting = this.request.busy;

	protected async delete(): Promise<void> {
		const to = this.to();
		if (to === undefined) return;
		await this.request.run(
			async () => {
				await this.context.categories.delete(this.category.id, to);
				return { deleted: true };
			},
			(error) => ({ error }),
		);
	}
}

export function injectDeleteCategory(): (categories: LibraryCategories, category: Category) => Promise<DeleteCategoryResult> {
	const open = injectRequestDialog<DeleteCategoryResult, DeleteCategoryContext>(DeleteCategoryDialog);
	return (categories, category) => open({ categories, category });
}
