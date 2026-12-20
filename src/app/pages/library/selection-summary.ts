import { computed, effect, inject, Injectable, signal, untracked } from '@angular/core';
import { ImageChoice, SelectedImages } from '@app/models/library-image';
import { ImagesService } from '@app/services/images.service';
import { BrowseQuery, browseQueryKey } from '@app/shared/browse-query';
import { ImageList } from './image-list';

interface Counting {
	libraryId: string;
	query: BrowseQuery;
	through: number;
	images: number;
}

export interface Chosen {
	libraryId: string;
	choice: ImageChoice;
	selected: SelectedImages;
}

@Injectable()
export class SelectionSummary {
	private readonly list = inject(ImageList);
	private readonly service = inject(ImagesService);

	private readonly version = signal(0);
	private loading: { key: string; selected: Promise<SelectedImages> } | null = null;
	private countGeneration = 0;
	private readonly matching = signal<{ count: number; through: number } | null>(null);

	readonly selected = signal<SelectedImages | null>(null);
	readonly error = signal<unknown>(null);

	readonly selectAllCount = computed(() => {
		if (this.list.everything() !== null) return null;
		const selected = this.list.selectedCount();
		const total = this.list.more() ? this.matching()?.count : this.list.images().length;
		return total !== undefined && selected < total ? total : null;
	});

	private readonly countFor = computed<Counting | null>(
		() => {
			const library = this.list.library();
			if (!library || this.list.everything() !== null || !this.list.more()) return null;
			const through = Math.max(library.newestImageId, this.list.newestLoaded());
			return { libraryId: library.id, query: this.list.query(), through, images: library.imageCount };
		},
		{
			equal: (a, b) =>
				a === b ||
				(a !== null &&
					b !== null &&
					a.libraryId === b.libraryId &&
					browseQueryKey(a.query) === browseQueryKey(b.query) &&
					a.through === b.through &&
					a.images === b.images),
		},
	);

	constructor() {
		effect(() => {
			const libraryId = this.list.libraryId();
			const choice = this.list.choice();
			this.version();
			if (libraryId === null || choice === null) {
				untracked(() => {
					this.loading = null;
					this.selected.set(null);
					this.error.set(null);
				});
				return;
			}
			if (this.list.viewerOpen() || this.list.boxing()) return;
			untracked(() => void this.selectedOf(libraryId, choice).catch(() => undefined));
		});
		let viewing = false;
		effect(() => {
			const open = this.list.viewerOpen();
			if (viewing && !open) untracked(() => this.reload());
			viewing = open;
		});
		effect(() => {
			const counting = this.countFor();
			untracked(() => void this.countMatching(counting));
		});
	}

	reload(): void {
		this.version.update((version) => version + 1);
	}

	selectAll(): void {
		const matching = this.matching();
		if (!this.list.more()) {
			this.list.selectLoaded();
		} else if (matching) {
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
		if (counting === null) {
			this.matching.set(null);
			return;
		}
		try {
			const total = await this.service.count(counting.libraryId, counting.query, counting.through);
			if (generation === this.countGeneration) this.matching.set({ count: total, through: counting.through });
		} catch {
			if (generation === this.countGeneration) this.matching.set(null);
		}
	}
}
