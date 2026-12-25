import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { FoldedSet } from '@app/models/library-image';
import { CountPipe } from '@app/shared/count-pipe';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideLayers } from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';

@Component({
	selector: 'kura-set-badge',
	imports: [CountPipe, DecimalPipe, NgIcon, HlmBadgeImports, HlmTooltipImports],
	providers: [provideIcons({ lucideLayers })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'absolute right-1.5 bottom-1.5' },
	template: `
		@let size = set().images.length + set().hiddenIds.length;
		@let label = size === 1 ? 'In a set' : 'Set of ' + (size | count: 'image');
		<span hlmBadge variant="secondary" [hlmTooltip]="label" [attr.aria-label]="label">
			<ng-icon name="lucideLayers" aria-hidden="true" />
			@if (size > 1) {
				{{ size | number }}
			}
		</span>
	`,
})
export class SetBadge {
	readonly set = input.required<FoldedSet>();
}
