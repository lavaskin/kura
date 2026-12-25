import { ChangeDetectionStrategy, Component, inject, linkedSignal, signal } from '@angular/core';
import { Router } from '@angular/router';
import { CategoryPicker } from '@app/components/category-picker/category-picker';
import { CategoriesService } from '@app/services/categories.service';
import { TagsService } from '@app/services/tags.service';
import { apiErrorMessage } from '@app/shared/api';
import { injectHoldOpenWhile } from '@app/shared/hold-open';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports, HlmDialogService } from '@spartan-ng/helm/dialog';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmLabelImports } from '@spartan-ng/helm/label';

interface NewTagContext {
	libraryId: string;
	categoryId: number | undefined;
}

@Component({
	selector: 'kura-new-tag-dialog',
	imports: [CategoryPicker, HlmButtonImports, HlmDialogImports, HlmInputImports, HlmLabelImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-6' },
	templateUrl: './new-tag-dialog.html',
})
export class NewTagDialog {
	protected readonly dialog = inject(BrnDialogRef);
	private readonly tags = inject(TagsService);
	private readonly router = inject(Router);
	private readonly context = injectBrnDialogContext<NewTagContext>();

	private readonly categories = inject(CategoriesService).of(this.context.libraryId);

	protected readonly choices = this.categories.list;
	protected readonly name = signal('');
	protected readonly categoryId = linkedSignal(() => this.context.categoryId ?? this.categories.default()?.id);
	protected readonly error = signal<string | null>(null);
	protected readonly making = signal(false);

	constructor() {
		injectHoldOpenWhile(this.making);
	}

	protected edit(event: Event): void {
		this.name.set((event.target as HTMLInputElement).value);
		this.error.set(null);
	}

	protected async make(event: Event): Promise<void> {
		event.preventDefault();
		this.making.set(true);
		try {
			const tag = await this.tags.create(this.context.libraryId, this.name(), this.categoryId());
			this.dialog.close();
			await this.router.navigate(['/libraries', this.context.libraryId, 'tags', tag.id]);
		} catch (error) {
			this.error.set(apiErrorMessage(error));
		} finally {
			this.making.set(false);
		}
	}
}

export function injectNewTag(): (libraryId: string, categoryId: number | undefined) => void {
	const dialogs = inject(HlmDialogService);
	return (libraryId, categoryId) => dialogs.open<void, NewTagContext>(NewTagDialog, { context: { libraryId, categoryId } });
}
