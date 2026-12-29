import { Component, computed, effect, inject, input, linkedSignal, signal, untracked } from '@angular/core';
import { LoadError } from '@app/components/load-error/load-error';
import { SectionCard } from '@app/components/section-card/section-card';
import { CategoryColour } from '@app/models/category';
import { CategoriesService } from '@app/services/categories.service';
import { attempt } from '@app/shared/api';
import { RemovalFocus } from '@app/shared/removal-focus';
import { TAG_COLOURS } from '@app/shared/tags';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { CategoryRow } from './category-row';
import { ColourPicker } from './colour-picker';

@Component({
	selector: 'kura-category-settings',
	imports: [
		LoadError,
		SectionCard,
		CategoryRow,
		ColourPicker,
		RemovalFocus,
		HlmButtonImports,
		HlmInputImports,
		HlmLabelImports,
		HlmSkeletonImports,
	],
	host: { class: 'block' },
	templateUrl: './category-settings.html',
})
export class CategorySettings {
	readonly libraryId = input.required<string>();
	readonly fallback = input.required<number | null>();
	readonly tidying = input(false);

	private readonly service = inject(CategoriesService);

	protected readonly categories = computed(() => this.service.of(this.libraryId()));
	protected readonly hasLevels = computed(() => this.categories().list().some((category) => category.folderLevel !== null));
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
		const added = await attempt({ busy: this.adding, error: this.error }, () => this.categories().add(this.name(), this.colour()));
		if (added) this.name.set('');
	}
}
