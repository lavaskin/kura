import { ChangeDetectionStrategy, Component, computed, input, output, signal } from '@angular/core';
import { FolderOrigin, ImportFolder } from '@app/models/folder';
import { CountPipe } from '@app/shared/count-pipe';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideChevronDown, lucideChevronRight, lucideFolder, lucidePencil } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { FolderSummary } from './folder-summary';

const ORIGINS: Record<FolderOrigin, (folder: ImportFolder) => string> = {
	suggested: () => '',
	name: (folder) => `As every folder named ${folder.name}`,
	corrected: () => 'Corrected',
	inInbox: () => 'In an inbox folder',
	undecided: (folder) => `Not decided: what every folder named ${folder.name} gives`,
	inUndecided: () => "In a folder whose name isn't decided",
	unsorted: () => 'Where Tidy puts images with no other place',
};

function topOf(path: string): string {
	const slash = path.indexOf('/');
	return slash < 0 ? path : path.slice(0, slash);
}

@Component({
	selector: 'kura-folder-list',
	imports: [CountPipe, NgIcon, FolderSummary, HlmButtonImports],
	providers: [provideIcons({ lucideChevronDown, lucideChevronRight, lucideFolder, lucidePencil })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	templateUrl: './folder-list.html',
})
export class FolderList {
	readonly libraryId = input.required<string>();
	readonly folders = input.required<readonly ImportFolder[]>();
	readonly disabled = input(false);
	readonly edit = output<ImportFolder>();

	protected readonly open = signal<ReadonlySet<string>>(new Set());
	private readonly inside = computed(() => {
		const counts = new Map<string, number>();
		for (const folder of this.folders()) {
			if (folder.depth > 1) counts.set(topOf(folder.path), (counts.get(topOf(folder.path)) ?? 0) + 1);
		}
		return counts;
	});
	protected readonly shown = computed(() => {
		const open = this.open();
		return this.folders().filter((folder) => folder.depth <= 1 || open.has(topOf(folder.path)));
	});
	protected readonly allOpen = computed(() => [...this.inside().keys()].every((top) => this.open().has(top)));

	protected originOf(folder: ImportFolder): string {
		return ORIGINS[folder.origin](folder);
	}

	protected insideOf(folder: ImportFolder): number {
		return folder.depth === 1 ? (this.inside().get(folder.path) ?? 0) : 0;
	}

	protected toggle(folder: ImportFolder): void {
		this.open.update((open) => {
			const next = new Set(open);
			if (!next.delete(folder.path)) next.add(folder.path);
			return next;
		});
	}

	protected toggleAll(): void {
		this.open.set(this.allOpen() ? new Set() : new Set(this.inside().keys()));
	}
}
