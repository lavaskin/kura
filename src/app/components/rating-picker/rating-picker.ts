import { ChangeDetectionStrategy, Component, inject, input, output } from '@angular/core';
import { Rating } from '@app/models/library-image';
import { PhoneWidth } from '@app/shared/phone-width';
import { RATING_LABELS, RATINGS } from '@app/shared/tags';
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
				[value]="rating() === 'unrated' ? null : rating()"
				(valueChange)="rate($event)"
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
	readonly rated = output<Rating>();

	protected readonly headingId = `rating-picker-${pickers++}`;
	protected readonly buttonSize = inject(PhoneWidth).buttonSize;
	protected readonly choices = RATINGS;
	protected readonly labels = RATING_LABELS;

	protected rate(rating: Rating | Rating[] | null | undefined): void {
		this.rated.emit(typeof rating === 'string' ? rating : 'unrated');
	}
}
