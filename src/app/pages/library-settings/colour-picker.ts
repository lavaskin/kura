import { ChangeDetectionStrategy, Component, input, model } from '@angular/core';
import { CategoryColour } from '@app/models/category';
import { CATEGORY_COLOURS, COLOUR_LABELS, COLOUR_SWATCHES } from '@app/shared/tags';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';

@Component({
	selector: 'kura-colour-picker',
	imports: [HlmToggleGroupImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	template: `
		<hlm-toggle-group
			type="single"
			variant="outline"
			size="sm"
			[attr.aria-label]="label()"
			[nullable]="false"
			[value]="colour()"
			(valueChange)="choose($event)"
		>
			@for (choice of choices; track choice) {
				<button hlmToggleGroupItem type="button" [value]="choice" [aria-label]="labels[choice]">
					<span class="size-3 rounded-full" [class]="swatches[choice]"></span>
				</button>
			}
		</hlm-toggle-group>
	`,
})
export class ColourPicker {
	readonly colour = model.required<CategoryColour>();
	readonly label = input.required<string>();

	protected readonly choices = CATEGORY_COLOURS;
	protected readonly labels = COLOUR_LABELS;
	protected readonly swatches = COLOUR_SWATCHES;

	protected choose(colour: CategoryColour | CategoryColour[] | null | undefined): void {
		if (typeof colour === 'string') this.colour.set(colour);
	}
}
