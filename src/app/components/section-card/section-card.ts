import { booleanAttribute, Component, input } from '@angular/core';

@Component({
	selector: 'section[kura-section-card]',
	host: { class: 'flex flex-col overflow-hidden rounded-lg border bg-card', '[attr.aria-labelledby]': 'headingId()' },
	templateUrl: './section-card.html',
})
export class SectionCard {
	readonly headingId = input.required<string>();
	readonly heading = input.required<string>();
	readonly description = input<string | null>(null);
	readonly descriptionId = input<string | null>(null);
	readonly headerOnly = input(false, { transform: booleanAttribute });
}
