import { ChangeDetectionStrategy, Component, computed, input, model } from '@angular/core';
import { Category } from '@app/models/category';
import { categoryLabel, COLOUR_TEXT } from '@app/shared/tags';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideChevronDown } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';

let pickers = 0;

@Component({
	selector: 'kura-category-picker',
	imports: [NgIcon, HlmButtonImports, HlmDropdownMenuImports],
	providers: [provideIcons({ lucideChevronDown })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	templateUrl: './category-picker.html',
})
export class CategoryPicker {
	readonly categories = input.required<readonly Category[]>();
	readonly categoryId = model.required<number | undefined>();
	readonly labelledBy = input.required<string>();
	readonly disabled = input(false);
	readonly none = input<string>();

	protected readonly id = `category-picker-${++pickers}`;
	protected readonly chosen = computed(() => this.categories().find((category) => category.id === this.categoryId()));
	protected readonly colours = COLOUR_TEXT;
	protected readonly label = categoryLabel;
}
