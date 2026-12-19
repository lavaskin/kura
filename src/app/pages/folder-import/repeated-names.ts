import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { ImportName } from '@app/models/folder';
import { CountPipe } from '@app/shared/count-pipe';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucidePencil } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';
import { FolderSummary } from './folder-summary';

@Component({
	selector: 'section[kura-repeated-names]',
	imports: [CountPipe, NgIcon, FolderSummary, HlmButtonImports, HlmToggleGroupImports],
	providers: [provideIcons({ lucidePencil })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-4 rounded-lg border bg-card p-4', 'aria-labelledby': 'repeated-names-heading' },
	templateUrl: './repeated-names.html',
})
export class RepeatedNames {
	readonly libraryId = input.required<string>();
	readonly names = input.required<readonly ImportName[]>();
	readonly disabled = input(false);
	readonly same = output<{ name: ImportName; same: boolean }>();
	readonly edit = output<ImportName>();

	protected choose(name: ImportName, value: string | string[] | null | undefined): void {
		if (value === 'same' || value === 'different') this.same.emit({ name, same: value === 'same' });
	}
}
