import { computed, effect, inject, Injectable, signal, untracked } from '@angular/core';
import { ImageChoice, SelectedImages } from '@app/models/library-image';
import { ImagesService } from '@app/services/images.service';
import { BrowseQuery, browseFilterKey } from '@app/shared/browse-query';
import { PhoneWidth } from '@app/shared/phone-width';
import { ImageList } from './image-list';

interface Counting {
	libraryId: string;
	query: BrowseQuery;
	through: number;
	images: number;
	version: number;
}

type Counted = { for: Counting; count: number; through: number } | { for: Counting; error: unknown };

export type MatchingCount =
	| { kind: 'none' }
	| { kind: 'counting' }
	| { kind: 'counted'; total: number }
	| { kind: 'failed'; error: unknown };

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

function sameImages(a: Counting, b: Counting): boolean {
	return a.libraryId === b.libraryId && browseFilterKey(a.query) === browseFilterKey(b.query);
}

@Injectable()
export class SelectionSummary {
	private readonly list = inject(ImageList);
	private readonly service = inject(ImagesService);
	private readonly phone = inject(PhoneWidth).phone;

	private readonly version = signal(0);
	private loading: { key: string; selected: Promise<SelectedImages> } | null = null;
	private countGeneration = 0;
	private readonly counted = signal<Counted | null>(null);
	private readonly selectedFor = signal<string | null>(null);

	readonly selected = signal<SelectedImages | null>(null);
	readonly error = signal<unknown>(null);

	private readonly choiceKey = computed(() => {
		const libraryId = this.list.libraryId();
		const choice = this.list.choice();
		return libraryId === null || choice === null ? null : `${libraryId} ${this.version()} ${JSON.stringify(choice)}`;
	});

	readonly stale = computed(() => this.selected() !== null && this.selectedFor() !== this.choiceKey());

	private readonly everythingSelected = computed(() => (this.list.everything()?.count ?? 0) > 0);

	private readonly countFor = computed<Counting | null>(
		() => {
			const library = this.list.library();
			if (this.phone() || !library || this.everythingSelected() || !this.list.more()) return null;
			const through = Math.max(library.newestImageId, this.list.newestLoaded());
			return { libraryId: library.id, query: this.list.query(), through, images: library.imageCount, version: this.version() };
		},
		{
			equal: (a, b) =>
				a === b || (a !== null && b !== null && sameImages(a, b) && a.through === b.through && a.images === b.images && a.version === b.version),
		},
	);

	private readonly matching = computed(() => {
		const counting = this.countFor();
		const counted = this.counted();
		return counting !== null && counted !== null && sameImages(counted.for, counting) ? counted : null;
	});

	readonly matchingCount = computed<MatchingCount>(() => {
		const everything = this.list.everything();
		if (everything !== null && everything.count > 0) return { kind: 'counted', total: everything.count };
		if (everything !== null && this.list.loadingFirstPage()) return { kind: 'none' };
		if (this.list.error() !== null) return { kind: 'none' };
		if (!this.list.loaded()) return { kind: 'counting' };
		if (!this.list.more()) return { kind: 'counted', total: this.list.loadedImageCount() };
		const matching = this.matching();
		if (matching === null) return { kind: 'counting' };
		if ('error' in matching) return { kind: 'failed', error: matching.error };
		return { kind: 'counted', total: matching.count };
	});

	readonly selectAllState = computed<SelectAll>(() => {
		const counted = this.matchingCount();
		if (counted.kind !== 'counted') return counted;
		if (counted.total === 0) return { kind: 'none' };
		if (this.everythingSelected()) return { kind: 'all', total: counted.total };
		return { kind: this.list.selectedCount() < counted.total ? 'offer' : 'all', total: counted.total };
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
		effect(() => {
			const counting = this.countFor();
			untracked(() => void this.countMatching(counting));
		});
	}

	reload(): void {
		this.version.update((version) => version + 1);
	}

	recount(): void {
		this.counted.set(null);
		void this.countMatching(this.countFor());
	}

	selectAll(): void {
		const matching = this.matching();
		if (!this.list.more()) {
			this.list.selectLoaded();
		} else if (matching !== null && 'count' in matching) {
			this.list.selectEverything(matching.count, matching.through);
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

	private async countMatching(counting: Counting | null): Promise<void> {
		const generation = ++this.countGeneration;
		if (counting === null) return;
		try {
			const total = await this.service.count(counting.libraryId, counting.query, counting.through);
			if (generation === this.countGeneration) this.counted.set({ for: counting, count: total, through: counting.through });
		} catch (error) {
			if (generation === this.countGeneration) this.counted.set({ for: counting, error });
		}
	}
}
