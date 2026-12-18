import { ChangeDetectionStrategy, Component, input, model } from '@angular/core';
import { TagCategory } from '@app/models/tag';
import { CATEGORY_CHOICES, CATEGORY_COLOURS } from '@app/shared/tags';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';

@Component({
	selector: 'kura-category-picker',
	imports: [HlmToggleGroupImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	template: `
		<hlm-toggle-group
			type="single"
			variant="outline"
			size="sm"
			[attr.aria-labelledby]="labelledBy()"
			[nullable]="false"
			[value]="category()"
			(valueChange)="choose($event)"
		>
			@for (choice of choices; track choice.value) {
				<button hlmToggleGroupItem type="button" [value]="choice.value">
					<span [class]="colours[choice.value]">{{ choice.label }}</span>
				</button>
			}
		</hlm-toggle-group>
	`,
})
export class CategoryPicker {
	readonly category = model.required<TagCategory>();
	readonly labelledBy = input.required<string>();

	protected readonly choices = CATEGORY_CHOICES;
	protected readonly colours = CATEGORY_COLOURS;

	protected choose(category: TagCategory | TagCategory[] | null | undefined): void {
		if (typeof category === 'string') this.category.set(category);
	}
}
