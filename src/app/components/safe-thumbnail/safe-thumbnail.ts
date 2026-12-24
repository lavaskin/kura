import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { SafeModeCover } from '@app/components/safe-mode-cover/safe-mode-cover';
import { hiddenName } from '@app/shared/safe-mode';

@Component({
	selector: 'kura-safe-thumbnail',
	imports: [SafeModeCover],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'contents' },
	template: `
		<img
			class="size-full object-contain"
			[class.blur-md]="hidden()"
			[class.scale-110]="hidden()"
			draggable="false"
			loading="lazy"
			decoding="async"
			[src]="src()"
			[alt]="alt()"
		/>
		@if (hidden()) {
			<kura-safe-mode-cover />
		}
	`,
})
export class SafeThumbnail {
	readonly src = input.required<string>();
	readonly name = input('');
	readonly hidden = input(false);

	protected readonly alt = computed(() => (this.name() ? hiddenName(this.name(), this.hidden()) : ''));
}
