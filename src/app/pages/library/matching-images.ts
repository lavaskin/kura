import { computed, effect, inject, Injectable, signal, untracked } from '@angular/core';
import { ImagesService } from '@app/services/images.service';
import { BrowseQuery, browseFilterKey } from '@app/shared/browse-query';
import { ImageList } from './image-list';

interface Counting {
	libraryId: string;
	query: BrowseQuery;
	through: number;
	images: number;
	version: number;
}

type Counted = { for: Counting; count: number } | { for: Counting; error: unknown };

export type MatchingCount =
	| { kind: 'none' }
	| { kind: 'counting' }
	| { kind: 'counted'; total: number; through: number }
	| { kind: 'failed'; error: unknown };

function sameImages(a: Counting, b: Counting): boolean {
	return a.libraryId === b.libraryId && browseFilterKey(a.query) === browseFilterKey(b.query);
}

@Injectable()
export class MatchingImages {
	private readonly list = inject(ImageList);
	private readonly service = inject(ImagesService);

	readonly wanted = signal(true);

	private readonly version = signal(0);
	private readonly counted = signal<Counted | null>(null);
	private generation = 0;

	private readonly countFor = computed<Counting | null>(
		() => {
			const library = this.list.library();
			if (!this.wanted() || !library || !this.list.more()) return null;
			const through = Math.max(library.newestImageId, this.list.newestLoaded());
			return { libraryId: library.id, query: this.list.query(), through, images: library.imageCount, version: this.version() };
		},
		{
			equal: (a, b) =>
				a === b || (a !== null && b !== null && sameImages(a, b) && a.through === b.through && a.images === b.images && a.version === b.version),
		},
	);

	readonly count = computed<MatchingCount>(() => {
		if (!this.wanted() || this.list.error() !== null) return { kind: 'none' };
		if (!this.list.loaded()) return { kind: 'counting' };
		if (!this.list.more()) return { kind: 'counted', total: this.list.loadedImageCount(), through: this.list.newestLoaded() };
		const counting = this.countFor();
		const counted = this.counted();
		if (counting === null || counted === null || !sameImages(counted.for, counting)) return { kind: 'counting' };
		if ('error' in counted) return { kind: 'failed', error: counted.error };
		return { kind: 'counted', total: counted.count, through: counted.for.through };
	});

	constructor() {
		effect(() => {
			const counting = this.countFor();
			untracked(() => void this.load(counting));
		});
	}

	refresh(): void {
		this.version.update((version) => version + 1);
	}

	retry(): void {
		this.counted.set(null);
		this.refresh();
	}

	private async load(counting: Counting | null): Promise<void> {
		const generation = ++this.generation;
		if (counting === null) return;
		try {
			const count = await this.service.count(counting.libraryId, counting.query, counting.through);
			if (generation === this.generation) this.counted.set({ for: counting, count });
		} catch (error) {
			if (generation === this.generation) this.counted.set({ for: counting, error });
		}
	}
}
