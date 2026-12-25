import { computed, effect, inject, Injectable, signal, untracked } from '@angular/core';
import { ImageChoice, SelectedImages } from '@app/models/library-image';
import { ImagesService } from '@app/services/images.service';
import { ImageList } from './image-list';
import { MatchingImages } from './matching-images';

export type SelectAll =
	| { kind: 'none' }
	| { kind: 'counting' }
	| { kind: 'offer' | 'all'; total: number }
	| { kind: 'failed'; error: unknown };

export interface Chosen {
	libraryId: string;
	choice: ImageChoice;
	selected: SelectedImages;
}

@Injectable()
export class SelectionSummary {
	private readonly list = inject(ImageList);
	private readonly service = inject(ImagesService);
	private readonly matching = inject(MatchingImages);

	private readonly version = signal(0);
	private loading: { key: string; selected: Promise<SelectedImages> } | null = null;
	private readonly selectedFor = signal<string | null>(null);

	readonly selected = signal<SelectedImages | null>(null);
	readonly error = signal<unknown>(null);

	private readonly choiceKey = computed(() => {
		const libraryId = this.list.libraryId();
		const choice = this.list.choice();
		return libraryId === null || choice === null ? null : `${libraryId} ${this.version()} ${JSON.stringify(choice)}`;
	});

	readonly stale = computed(() => this.selected() !== null && this.selectedFor() !== this.choiceKey());

	readonly selectAllState = computed<SelectAll>(() => {
		const everything = this.list.everything();
		if (everything !== null && everything.count > 0) return { kind: 'all', total: everything.count };
		if (everything !== null && this.list.loadingFirstPage()) return { kind: 'none' };
		const matching = this.matching.count();
		if (matching.kind !== 'counted') return matching;
		if (matching.total === 0) return { kind: 'none' };
		return { kind: this.list.selectedCount() < matching.total ? 'offer' : 'all', total: matching.total };
	});

	constructor() {
		effect(() => {
			const libraryId = this.list.libraryId();
			const choice = this.list.choice();
			this.version();
			if (libraryId === null || choice === null) {
				untracked(() => {
					this.loading = null;
					this.selected.set(null);
					this.selectedFor.set(null);
					this.error.set(null);
				});
				return;
			}
			if (this.list.viewerOpen() || this.list.boxing()) return;
			untracked(() => void this.selectedOf(libraryId, choice).catch(() => undefined));
		});
		let viewing = false;
		let seenEdits = 0;
		effect(() => {
			const open = this.list.viewerOpen();
			const edits = this.list.viewerEdits();
			if (!open && (viewing || edits !== seenEdits)) untracked(() => this.reload());
			viewing = open;
			seenEdits = edits;
		});
	}

	reload(): void {
		this.version.update((version) => version + 1);
		this.matching.refresh();
	}

	selectAll(): void {
		const matching = this.matching.count();
		if (!this.list.more()) {
			this.list.selectLoaded();
		} else if (matching.kind === 'counted') {
			this.list.selectEverything(matching.total, matching.through);
		}
	}

	async current(): Promise<Chosen | null> {
		const libraryId = this.list.libraryId();
		const choice = this.list.choice();
		if (libraryId === null || choice === null) return null;
		return { libraryId, choice, selected: await this.selectedOf(libraryId, choice) };
	}

	private selectedOf(libraryId: string, choice: ImageChoice): Promise<SelectedImages> {
		const key = `${libraryId} ${untracked(this.version)} ${JSON.stringify(choice)}`;
		if (this.loading?.key === key) return this.loading.selected;
		const selected = this.service.selected(libraryId, choice);
		const loading = { key, selected };
		this.loading = loading;
		this.error.set(null);
		selected.then(
			(value) => {
				if (this.loading !== loading) return;
				this.selected.set(value);
				this.selectedFor.set(key);
				this.list.recounted(value.count);
			},
			(error: unknown) => {
				if (this.loading !== loading) return;
				this.loading = null;
				this.error.set(error);
			},
		);
		return selected;
	}
}
