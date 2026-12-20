import { HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { computed, effect, inject, Injectable, LOCALE_ID, signal, untracked } from '@angular/core';
import { injectDeleteImages } from '@app/components/delete-images-dialog/delete-images-dialog';
import { ImageChoice, ImagesBefore, ImagesChange, Rating, SelectedImages } from '@app/models/library-image';
import { SelectedTag } from '@app/models/tag';
import { ImagesService } from '@app/services/images.service';
import { TagsService } from '@app/services/tags.service';
import { apiErrorMessage } from '@app/shared/api';
import { BrowseQuery, browseQueryKey } from '@app/shared/browse-query';
import { count } from '@app/shared/count-pipe';
import { RATING_LABELS } from '@app/shared/tags';
import { BigChange, injectConfirmBigChange } from './big-change-dialog';
import { ImageList } from './image-list';

const BIG_CHANGE = 100;

type GridEdit =
	| { kind: 'tagged' | 'untagged'; libraryId: string; tagId: number; ids: number[] }
	| { kind: 'changed'; libraryId: string; before: ImagesBefore[] }
	| { kind: 'deleted'; libraryId: string; ids: number[] };

interface Counting {
	libraryId: string;
	query: BrowseQuery;
	through: number;
	images: number;
}

interface Chosen {
	libraryId: string;
	choice: ImageChoice;
	selected: SelectedImages;
}

function gone(error: unknown): boolean {
	return error instanceof HttpErrorResponse && error.status === HttpStatusCode.NotFound;
}

function changedIds(before: readonly ImagesBefore[]): number[] {
	return before.flatMap((images) => images.ids);
}

@Injectable()
export class GridEdits {
	private readonly list = inject(ImageList);
	private readonly service = inject(ImagesService);
	private readonly tags = inject(TagsService);
	private readonly locale = inject(LOCALE_ID);
	private readonly confirm = injectConfirmBigChange();
	private readonly deleteImages = injectDeleteImages();

	private readonly history: GridEdit[] = [];
	private readonly version = signal(0);
	private queue: Promise<unknown> = Promise.resolve();
	private loading: { key: string; selected: Promise<SelectedImages> } | null = null;
	private counting = 0;

	readonly selected = signal<SelectedImages | null>(null);
	readonly selectedError = signal<unknown>(null);
	readonly acting = signal(false);
	readonly error = signal<string | null>(null);
	private readonly pendingRating = signal<Rating | null>(null);
	private readonly matching = signal<{ count: number; through: number } | null>(null);

	readonly rating = computed<Rating | null>(() => {
		const pending = this.pendingRating();
		if (pending !== null) return pending;
		const ratings = this.selected()?.ratings ?? [];
		return ratings.length === 1 ? ratings[0].rating : null;
	});
	readonly selectAllCount = computed(() => {
		if (this.list.everything() !== null) return null;
		const selected = this.list.selectedCount();
		const total = this.list.more() ? this.matching()?.count : this.list.images().length;
		return total !== undefined && selected < total ? total : null;
	});

	private readonly countFor = computed<Counting | null>(
		() => {
			const library = this.list.library();
			if (!library || this.list.selectedCount() === 0 || this.list.everything() !== null || !this.list.more()) return null;
			return { libraryId: library.id, query: this.list.query(), through: library.newestImageId, images: library.imageCount };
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
					this.selectedError.set(null);
				});
				return;
			}
			if (this.list.viewerOpen() || this.list.boxing()) return;
			untracked(() => void this.selectedOf(libraryId, choice).catch(() => undefined));
		});
		effect(() => {
			this.list.libraryId();
			untracked(() => (this.history.length = 0));
		});
		let viewing = false;
		effect(() => {
			const open = this.list.viewerOpen();
			if (viewing && !open) untracked(() => this.version.update((version) => version + 1));
			viewing = open;
		});
		effect(() => {
			const counting = this.countFor();
			untracked(() => void this.countMatching(counting));
		});
	}

	retry(): void {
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

	addTag(typed: string): Promise<void> {
		return this.act(async ({ libraryId, choice, selected }) => {
			let tag: string | number = typed;
			if (selected.count > BIG_CHANGE) {
				const resolved = await this.tags.resolve(libraryId, typed);
				const had = selected.tags.find((candidate) => candidate.id === resolved.id)?.count ?? 0;
				const confirmed = await this.confirmed(selected.count - had, (images) => ({
					title: `Add ${resolved.name} to ${images}?`,
					description: 'Ctrl+Z takes it off them again.',
					confirm: 'Add',
				}));
				if (!confirmed) return;
				tag = resolved.id ?? typed;
			}
			await this.tagged(libraryId, choice, tag);
		});
	}

	addToRest(tag: SelectedTag): Promise<void> {
		return this.act(async ({ libraryId, choice, selected }) => {
			const confirmed = await this.confirmed(selected.count - tag.count, (images) => ({
				title: `Add ${tag.name} to ${images}?`,
				description: 'Ctrl+Z takes it off them again.',
				confirm: 'Add',
			}));
			if (confirmed) await this.tagged(libraryId, choice, tag.id);
		});
	}

	removeTag(tag: SelectedTag): Promise<void> {
		return this.act(async ({ libraryId, choice }) => {
			const confirmed = await this.confirmed(tag.given, (images) => ({
				title: `Remove ${tag.name} from ${images}?`,
				description: 'Ctrl+Z puts it back.',
				confirm: 'Remove',
			}));
			if (!confirmed) return;
			const { ids } = await this.service.untagMany(libraryId, choice, tag.id);
			if (ids.length > 0) this.history.push({ kind: 'untagged', libraryId, tagId: tag.id, ids });
		});
	}

	rate(rating: Rating): Promise<void> {
		this.pendingRating.set(rating);
		return this.act(async ({ libraryId, choice, selected }) => {
			this.pendingRating.set(rating);
			const had = selected.ratings.find((counted) => counted.rating === rating)?.count ?? 0;
			const clearing = rating === 'unrated';
			const confirmed = await this.confirmed(selected.count - had, (images) => ({
				title: clearing ? `Clear the rating of ${images}?` : `Rate ${images} ${RATING_LABELS[rating].toLowerCase()}?`,
				description: 'Ctrl+Z gives them back the ratings they had.',
				confirm: clearing ? 'Clear' : 'Rate',
			}));
			if (!confirmed) return;
			const { before } = await this.service.change(libraryId, choice, { rating });
			this.list.rated(changedIds(before), rating);
			if (before.length > 0) this.history.push({ kind: 'changed', libraryId, before });
		});
	}

	archive(archived: boolean): Promise<void> {
		return this.act(async ({ libraryId, choice, selected }) => {
			const confirmed = await this.confirmed(archived ? selected.inbox : selected.archived, (images) =>
				archived
					? { title: `Archive ${images}?`, description: 'Ctrl+Z moves them back to the inbox.', confirm: 'Archive' }
					: { title: `Move ${images} to the inbox?`, description: 'Ctrl+Z archives them again.', confirm: 'Move to inbox' },
			);
			if (!confirmed) return;
			const { before } = await this.service.change(libraryId, choice, { archived });
			this.list.archived(changedIds(before), archived);
			this.list.clearSelection();
			if (before.length > 0) this.history.push({ kind: 'changed', libraryId, before });
		});
	}

	delete(): Promise<void> {
		return this.act(async ({ libraryId, choice, selected }) => {
			const one = selected.count === 1 && 'ids' in choice ? this.list.images().find((image) => image.id === choice.ids[0]) : undefined;
			const result = await this.deleteImages({ count: selected.count, files: selected.files, name: one?.fileName ?? null }, () =>
				this.service.deleteMany(libraryId, choice),
			);
			if (result === undefined) return;
			if ('error' in result) {
				this.error.set(result.error);
				await this.list.reload();
				return;
			}
			this.list.removed(result.deleted);
			this.list.clearSelection();
			if (result.deleted.length > 0) this.history.push({ kind: 'deleted', libraryId, ids: result.deleted });
		});
	}

	undo(): Promise<void> {
		return this.run(async () => {
			const edit = this.history.pop();
			if (!edit) return;
			try {
				await this.revert(edit);
			} catch (error) {
				if (!gone(error)) this.history.push(edit);
				throw error;
			}
		});
	}

	private async revert(edit: GridEdit): Promise<void> {
		const here = edit.libraryId === this.list.libraryId();
		switch (edit.kind) {
			case 'tagged':
				await this.service.untagMany(edit.libraryId, { ids: edit.ids }, edit.tagId);
				return;
			case 'untagged':
				await this.service.tagMany(edit.libraryId, { ids: edit.ids }, edit.tagId);
				return;
			case 'changed':
				for (const before of edit.before) {
					const change: ImagesChange = {};
					if (before.archived !== null) change.archived = before.archived;
					if (before.rating !== null) change.rating = before.rating;
					await this.service.change(edit.libraryId, { ids: before.ids }, change);
					if (here && before.archived !== null) this.list.archived(before.ids, before.archived);
					if (here && before.rating !== null) this.list.rated(before.ids, before.rating);
				}
				if (here && edit.before.some((before) => before.archived !== null) && this.list.query().show !== 'all') {
					await this.list.refresh();
				}
				return;
			case 'deleted': {
				const { warning } = await this.service.restore(edit.libraryId, edit.ids);
				if (here) await this.list.refresh();
				if (warning) this.error.set(warning);
				return;
			}
		}
	}

	private async tagged(libraryId: string, choice: ImageChoice, tag: string | number): Promise<void> {
		const { tagId, ids } = await this.service.tagMany(libraryId, choice, tag);
		if (ids.length > 0) this.history.push({ kind: 'tagged', libraryId, tagId, ids });
	}

	private async confirmed(touching: number, change: (images: string) => BigChange): Promise<boolean> {
		return touching <= BIG_CHANGE || this.confirm(change(count(touching, this.locale, 'image')));
	}

	private selectedOf(libraryId: string, choice: ImageChoice): Promise<SelectedImages> {
		const key = `${libraryId} ${untracked(this.version)} ${JSON.stringify(choice)}`;
		if (this.loading?.key === key) return this.loading.selected;
		const selected = this.service.selected(libraryId, choice);
		const loading = { key, selected };
		this.loading = loading;
		this.selectedError.set(null);
		selected.then(
			(value) => {
				if (this.loading !== loading) return;
				this.selected.set(value);
				this.list.everything.update((everything) => everything && { ...everything, count: value.count });
			},
			(error: unknown) => {
				if (this.loading !== loading) return;
				this.loading = null;
				this.selectedError.set(error);
			},
		);
		return selected;
	}

	private async chosen(): Promise<Chosen | null> {
		const libraryId = this.list.libraryId();
		const choice = this.list.choice();
		if (libraryId === null || choice === null) return null;
		return { libraryId, choice, selected: await this.selectedOf(libraryId, choice) };
	}

	private async countMatching(counting: Counting | null): Promise<void> {
		const generation = ++this.counting;
		if (counting === null) {
			this.matching.set(null);
			return;
		}
		try {
			const total = await this.service.count(counting.libraryId, counting.query, counting.through);
			if (generation === this.counting) this.matching.set({ count: total, through: counting.through });
		} catch {
			if (generation === this.counting) this.matching.set(null);
		}
	}

	private act(task: (chosen: Chosen) => Promise<void>): Promise<void> {
		return this.run(async () => {
			const chosen = await this.chosen();
			if (chosen) await task(chosen);
		});
	}

	private run(task: () => Promise<void>): Promise<void> {
		const next = this.queue.then(async () => {
			this.error.set(null);
			this.acting.set(true);
			try {
				await task();
			} catch (error) {
				this.error.set(apiErrorMessage(error));
			} finally {
				this.version.update((version) => version + 1);
				await this.chosen().catch(() => null);
				this.pendingRating.set(null);
				this.acting.set(false);
			}
		});
		this.queue = next;
		return next;
	}
}
