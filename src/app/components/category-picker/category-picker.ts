import { ChangeDetectionStrategy, Component, input, model } from '@angular/core';
import { Category } from '@app/models/category';
import { categoryLabel, COLOUR_TEXT } from '@app/shared/tags';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';

@Component({
	selector: 'kura-category-picker',
	imports: [HlmToggleGroupImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	template: `
		<hlm-toggle-group
			class="flex-wrap"
			type="single"
			variant="outline"
			size="sm"
			[attr.aria-labelledby]="labelledBy()"
			[nullable]="false"
			[value]="categoryId()"
			(valueChange)="choose($event)"
		>
			@for (category of categories(); track category.id) {
				<button hlmToggleGroupItem type="button" [value]="category.id">
					<span [class]="colours[category.colour]">{{ label(category.name) }}</span>
				</button>
			}
		</hlm-toggle-group>
	`,
})
export class CategoryPicker {
	readonly categories = input.required<readonly Category[]>();
	readonly categoryId = model.required<number | undefined>();
	readonly labelledBy = input.required<string>();

	protected readonly colours = COLOUR_TEXT;
	protected readonly label = categoryLabel;

	protected choose(categoryId: number | number[] | null | undefined): void {
		if (typeof categoryId === 'number') this.categoryId.set(categoryId);
	}
}
