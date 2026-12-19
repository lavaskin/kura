import { ChangeDetectionStrategy, Component, computed, input, linkedSignal, signal } from '@angular/core';
import { Category, CategoryColour } from '@app/models/category';
import { LibraryCategories } from '@app/services/categories.service';
import { apiErrorMessage } from '@app/shared/api';
import { CountPipe } from '@app/shared/count-pipe';
import { categoryLabel, COLOUR_TEXT } from '@app/shared/tags';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowDown, lucideArrowUp, lucideTrash2, lucideX } from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { ColourPicker } from './colour-picker';
import { injectDeleteCategory } from './delete-category-dialog';

@Component({
	selector: 'li[kura-category-row]',
	imports: [CountPipe, NgIcon, ColourPicker, HlmBadgeImports, HlmButtonImports, HlmInputImports],
	providers: [provideIcons({ lucideArrowDown, lucideArrowUp, lucideTrash2, lucideX })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-3 py-4' },
	templateUrl: './category-row.html',
})
export class CategoryRow {
	readonly categories = input.required<LibraryCategories>();
	readonly category = input.required<Category>();
	readonly index = input.required<number>();
	readonly last = input.required<boolean>();

	private readonly deleteCategory = injectDeleteCategory();

	protected readonly label = computed(() => categoryLabel(this.category().name));
	protected readonly colour = computed(() => COLOUR_TEXT[this.category().colour]);
	protected readonly name = linkedSignal(() => this.category().name);
	protected readonly prefix = signal('');
	protected readonly error = signal<string | null>(null);
	protected readonly acting = signal(false);

	protected edit(field: 'name' | 'prefix', event: Event): void {
		this[field].set((event.target as HTMLInputElement).value);
		this.error.set(null);
	}

	protected async rename(): Promise<void> {
		const id = this.category().id;
		if (this.acting() || this.name().trim() === this.category().name) return;
		await this.act(() => this.categories().change(id, { name: this.name() }));
		const saved = this.categories().byId().get(id);
		if (saved && this.error() === null) this.name.set(saved.name);
	}

	protected revert(event: Event): void {
		this.name.set(this.category().name);
		this.error.set(null);
		(event.target as HTMLElement).blur();
	}

	protected recolour(colour: CategoryColour): Promise<void> {
		return this.act(() => this.categories().change(this.category().id, { colour }));
	}

	protected move(by: number): Promise<void> {
		return this.act(() => this.categories().change(this.category().id, { position: this.index() + by }));
	}

	protected makeDefault(): Promise<void> {
		return this.act(() => this.categories().change(this.category().id, { default: true }));
	}

	protected async addPrefix(event: Event): Promise<void> {
		event.preventDefault();
		const prefix = this.prefix().trim();
		if (!prefix) return;
		await this.act(() => this.categories().addPrefix(this.category().id, prefix));
		if (this.error() === null) this.prefix.set('');
	}

	protected removePrefix(prefix: string): Promise<void> {
		return this.act(() => this.categories().removePrefix(this.category().id, prefix));
	}

	protected async delete(): Promise<void> {
		this.error.set(null);
		const result = await this.deleteCategory(this.categories(), this.category());
		if (result && 'error' in result) this.error.set(result.error);
	}

	private async act(action: () => Promise<void>): Promise<void> {
		this.acting.set(true);
		this.error.set(null);
		try {
			await action();
		} catch (error) {
			this.error.set(apiErrorMessage(error));
		} finally {
			this.acting.set(false);
		}
	}
}
