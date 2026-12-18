import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { TagCategory } from '@app/models/tag';
import { TagsService } from '@app/services/tags.service';
import { apiErrorMessage } from '@app/shared/api';
import { CATEGORY_COLOURS, CATEGORY_LABELS, TAG_CATEGORIES } from '@app/shared/tags';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports, HlmDialogService } from '@spartan-ng/helm/dialog';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';

interface NewTagContext {
	libraryId: string;
	category: TagCategory;
}

@Component({
	selector: 'kura-new-tag-dialog',
	imports: [HlmButtonImports, HlmDialogImports, HlmInputImports, HlmLabelImports, HlmToggleGroupImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-6' },
	templateUrl: './new-tag-dialog.html',
})
export class NewTagDialog {
	protected readonly dialog = inject(BrnDialogRef);
	private readonly tags = inject(TagsService);
	private readonly router = inject(Router);
	private readonly context = injectBrnDialogContext<NewTagContext>();

	protected readonly name = signal('');
	protected readonly category = signal<TagCategory>(this.context.category);
	protected readonly error = signal<string | null>(null);
	protected readonly adding = signal(false);
	protected readonly categories = TAG_CATEGORIES.map((value) => ({ value, label: CATEGORY_LABELS[value] }));
	protected readonly colours = CATEGORY_COLOURS;

	protected edit(event: Event): void {
		this.name.set((event.target as HTMLInputElement).value);
		this.error.set(null);
	}

	protected choose(category: TagCategory | TagCategory[] | null | undefined): void {
		if (typeof category === 'string') this.category.set(category);
	}

	protected async add(event: Event): Promise<void> {
		event.preventDefault();
		this.adding.set(true);
		try {
			const tag = await this.tags.create(this.context.libraryId, this.name(), this.category());
			this.dialog.close();
			await this.router.navigate(['/libraries', this.context.libraryId, 'tags', tag.id]);
		} catch (error) {
			this.error.set(apiErrorMessage(error));
		} finally {
			this.adding.set(false);
		}
	}
}

export function injectNewTag(): (libraryId: string, category: TagCategory) => void {
	const dialogs = inject(HlmDialogService);
	return (libraryId, category) => dialogs.open<void, NewTagContext>(NewTagDialog, { context: { libraryId, category } });
}
