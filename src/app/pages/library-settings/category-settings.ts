import { ChangeDetectionStrategy, Component, computed, effect, inject, input, linkedSignal, signal, untracked } from '@angular/core';
import { LoadError } from '@app/components/load-error/load-error';
import { CategoryColour } from '@app/models/category';
import { CategoriesService } from '@app/services/categories.service';
import { LibrariesService } from '@app/services/libraries.service';
import { apiErrorMessage } from '@app/shared/api';
import { TAG_COLOURS } from '@app/shared/tags';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { CategoryRow } from './category-row';
import { ColourPicker } from './colour-picker';

@Component({
	selector: 'section[kura-category-settings]',
	imports: [LoadError, CategoryRow, ColourPicker, HlmButtonImports, HlmInputImports, HlmLabelImports, HlmSkeletonImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-4 rounded-lg border bg-card p-4', 'aria-labelledby': 'categories-heading' },
	templateUrl: './category-settings.html',
})
export class CategorySettings {
	readonly libraryId = input.required<string>();

	private readonly service = inject(CategoriesService);
	private readonly libraries = inject(LibrariesService);

	protected readonly categories = computed(() => this.service.of(this.libraryId()));
	protected readonly fallback = computed(() => {
		const libraries = this.libraries.libraries.hasValue() ? this.libraries.libraries.value() : [];
		return libraries.find((library) => library.id === this.libraryId())?.fallbackCategoryId ?? null;
	});
	protected readonly name = signal('');
	protected readonly colour = linkedSignal<CategoryColour>(() => {
		const used = new Set(this.categories().list().map((category) => category.colour));
		return TAG_COLOURS.find((colour) => !used.has(colour)) ?? TAG_COLOURS[0];
	});
	protected readonly error = signal<string | null>(null);
	protected readonly adding = signal(false);
	protected readonly placeholders = Array.from({ length: 5 }, (_, i) => i);

	constructor() {
		effect(() => {
			const libraryId = this.libraryId();
			untracked(() => this.service.fresh(libraryId));
		});
	}

	protected edit(event: Event): void {
		this.name.set((event.target as HTMLInputElement).value);
		this.error.set(null);
	}

	protected async add(event: Event): Promise<void> {
		event.preventDefault();
		if (this.adding()) return;
		this.adding.set(true);
		this.error.set(null);
		try {
			await this.categories().add(this.name(), this.colour());
			this.name.set('');
		} catch (error) {
			this.error.set(apiErrorMessage(error));
		} finally {
			this.adding.set(false);
		}
	}
}
