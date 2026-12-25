import { computed, inject, Injectable, signal } from '@angular/core';
import { Tag, TagSort } from '@app/models/tag';
import { TagsService } from '@app/services/tags.service';

const PAGE_SIZE = 200;
const LARGEST_PAGE = 500;

export interface TagQuery {
	search: string;
	categories: number[];
	sort: TagSort;
}

@Injectable()
export class TagList {
	private readonly service = inject(TagsService);

	readonly tags = signal<Tag[]>([]);
	readonly total = signal(0);
	readonly loaded = signal(false);
	readonly error = signal<unknown>(null);
	readonly loadingMore = signal(false);
	readonly more = computed(() => this.tags().length < this.total());

	private shown: { libraryId: string; query: TagQuery } | null = null;
	private ofShownQuery = false;
	private wanted = PAGE_SIZE;
	private generation = 0;

	load(libraryId: string, query: TagQuery): Promise<void> {
		const otherLibrary = libraryId !== this.shown?.libraryId;
		if (otherLibrary) {
			this.tags.set([]);
			this.total.set(0);
			this.loaded.set(false);
		}
		if (otherLibrary || query !== this.shown?.query) {
			this.ofShownQuery = false;
			this.wanted = PAGE_SIZE;
			this.loadingMore.set(false);
		}
		this.shown = { libraryId, query };
		this.error.set(null);
		return this.fetch(false);
	}

	async loadMore(): Promise<void> {
		if (this.shown === null || !this.ofShownQuery || this.loadingMore()) return;
		const { libraryId, query } = this.shown;
		const generation = this.generation;
		const offset = this.tags().length;
		this.wanted = offset + PAGE_SIZE;
		this.loadingMore.set(true);
		try {
			const page = await this.service.list(libraryId, { ...query, offset, limit: PAGE_SIZE });
			if (generation !== this.generation) return;
			const known = new Set(this.tags().map((tag) => tag.id));
			this.tags.update((tags) => [...tags, ...page.tags.filter((tag) => !known.has(tag.id))]);
			this.total.set(page.total);
		} catch (error) {
			if (generation === this.generation) this.error.set(error);
		} finally {
			if (generation === this.generation) this.loadingMore.set(false);
		}
	}

	deleted(libraryId: string, tagId: number): void {
		if (libraryId !== this.shown?.libraryId) return;
		if (this.tags().some((tag) => tag.id === tagId)) {
			this.tags.update((tags) => tags.filter((tag) => tag.id !== tagId));
			this.total.update((total) => total - 1);
		}
		void this.refresh();
	}

	refresh(): Promise<void> {
		return this.fetch(true);
	}

	private async fetch(quietly: boolean): Promise<void> {
		if (this.shown === null) return;
		const { libraryId, query } = this.shown;
		const generation = ++this.generation;
		const tags = new Map<number, Tag>();
		let offset = 0;
		let total: number;
		try {
			do {
				const limit = Math.min(LARGEST_PAGE, this.wanted - offset);
				const page = await this.service.list(libraryId, { ...query, offset, limit });
				if (generation !== this.generation) return;
				for (const tag of page.tags) tags.set(tag.id, tag);
				offset += limit;
				total = page.total;
			} while (offset < Math.min(this.wanted, total));
			this.tags.set([...tags.values()]);
			this.total.set(total);
			this.loaded.set(true);
			this.error.set(null);
			this.ofShownQuery = true;
		} catch (error) {
			if (generation !== this.generation) return;
			const nothingToShow = this.tags().length === 0 && this.more();
			if (!quietly || !this.ofShownQuery || nothingToShow) this.error.set(error);
		} finally {
			if (generation === this.generation) this.loadingMore.set(false);
		}
	}
}
