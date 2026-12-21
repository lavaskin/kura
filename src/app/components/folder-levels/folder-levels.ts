import { booleanAttribute, ChangeDetectionStrategy, Component, computed, inject, input, output } from '@angular/core';
import { CategoryPicker } from '@app/components/category-picker/category-picker';
import { CategoriesService } from '@app/services/categories.service';
import { folderLevelLabel } from '@app/shared/folder-levels';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucidePlus, lucideX } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';

@Component({
	selector: 'section[kura-folder-levels]',
	imports: [NgIcon, CategoryPicker, HlmButtonImports, HlmLabelImports, HlmSwitchImports],
	providers: [provideIcons({ lucidePlus, lucideX })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-4 rounded-lg border bg-card p-4', 'aria-labelledby': 'folder-levels-heading' },
	templateUrl: './folder-levels.html',
})
export class FolderLevels {
	readonly libraryId = input.required<string>();
	readonly levels = input.required<readonly number[]>();
	readonly disabled = input(false);
	readonly nested = input.required<boolean>();
	readonly fallback = input.required<number | null>();
	readonly withFallback = input(false, { transform: booleanAttribute });
	readonly changed = output<number[]>();
	readonly nestedChanged = output<boolean>();
	readonly fallbackChanged = output<number | null>();

	private readonly categoriesService = inject(CategoriesService);
	protected readonly categories = computed(() => this.categoriesService.of(this.libraryId()));
	protected readonly fallbackChoices = computed(() => this.categories().list().filter((category) => !this.levels().includes(category.id)));
	protected readonly unused = computed(() => this.fallbackChoices().find((category) => category.id !== this.fallback()));
	protected readonly levelLabel = folderLevelLabel;

	protected set(index: number, categoryId: number | undefined): void {
		if (categoryId === undefined || this.disabled()) return;
		const levels = [...this.levels()];
		const other = levels.indexOf(categoryId);
		if (other >= 0) levels[other] = levels[index];
		levels[index] = categoryId;
		this.changed.emit(levels);
	}

	protected remove(index: number): void {
		this.changed.emit(this.levels().filter((_, i) => i !== index));
	}

	protected add(): void {
		const unused = this.unused();
		if (unused) this.changed.emit([...this.levels(), unused.id]);
	}

	protected chooseFallback(categoryId: number | undefined): void {
		if (!this.disabled()) this.fallbackChanged.emit(categoryId ?? null);
	}
}
