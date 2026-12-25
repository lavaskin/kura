import { ChangeDetectionStrategy, Component, computed, inject, input, output, viewChild } from '@angular/core';
import { Rating } from '@app/models/library-image';
import { PhoneWidth } from '@app/shared/phone-width';
import { RATING_LABELS, RATINGS } from '@app/shared/tags';
import { BrnToggleGroup } from '@spartan-ng/brain/toggle-group';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';

let pickers = 0;

@Component({
	selector: 'kura-rating-picker',
	imports: [HlmToggleGroupImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col' },
	template: `
		<section class="flex flex-col gap-2" [attr.aria-labelledby]="headingId">
			<h3 class="text-xs font-semibold text-muted-foreground" [id]="headingId">Rating</h3>
			<hlm-toggle-group
				type="single"
				variant="outline"
				[size]="buttonSize('sm')"
				[attr.aria-labelledby]="headingId"
				[value]="shown()"
				(valueChange)="press($event)"
			>
				@for (choice of choices; track choice) {
					<button hlmToggleGroupItem type="button" [value]="choice">{{ labels[choice] }}</button>
				}
			</hlm-toggle-group>
		</section>
	`,
})
export class RatingPicker {
	readonly rating = input.required<Rating | null>();
	readonly pressed = output<Rating>();

	private readonly group = viewChild.required(BrnToggleGroup);
	protected readonly shown = computed(() => {
		const rating = this.rating();
		return rating === 'unrated' ? null : rating;
	});
	protected readonly headingId = `rating-picker-${pickers++}`;
	protected readonly buttonSize = inject(PhoneWidth).buttonSize;
	protected readonly choices = RATINGS;
	protected readonly labels = RATING_LABELS;

	protected press(value: Rating | Rating[] | null | undefined): void {
		const shown = this.shown();
		this.group().value.set(shown);
		const pressed = typeof value === 'string' ? value : shown;
		if (pressed !== null) this.pressed.emit(pressed);
	}
}
