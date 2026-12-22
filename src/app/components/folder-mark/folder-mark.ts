import { ChangeDetectionStrategy, Component } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideFolder } from '@ng-icons/lucide';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';

@Component({
	selector: 'kura-folder-mark',
	imports: [NgIcon, HlmTooltipImports],
	providers: [provideIcons({ lucideFolder })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex shrink-0' },
	template: `
		<span
			class="flex size-6 items-center justify-center rounded-md text-xs text-muted-foreground outline-none focus-visible:ring-3 focus-visible:ring-ring/50"
			role="img"
			tabindex="0"
			aria-label="From its folder"
			hlmTooltip="From its folder"
		>
			<ng-icon name="lucideFolder" aria-hidden="true" />
		</span>
	`,
})
export class FolderMark {}
