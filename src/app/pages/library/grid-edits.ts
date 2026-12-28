import { computed, effect, inject, Injectable, LOCALE_ID, signal, untracked } from '@angular/core';
import { BigChange, injectConfirmBigChange } from '@app/components/big-change-dialog/big-change-dialog';
import { injectDeleteImages } from '@app/components/delete-images-dialog/delete-images-dialog';
import { ImageChoice, ImagesBefore, ImagesChange, Rating, SelectedImages } from '@app/models/library-image';
import { SelectedTag } from '@app/models/tag';
import { ImagesService } from '@app/services/images.service';
import { LibrariesService } from '@app/services/libraries.service';
import { MakeSetChoice, SetsService } from '@app/services/sets.service';
import { TagsService } from '@app/services/tags.service';
import { apiErrorMessage, isNotFound } from '@app/shared/api';
import { orderOf } from '@app/shared/browse-query';
import { count } from '@app/shared/count-pipe';
import { RATING_LABELS } from '@app/shared/tags';
import { ImageList } from './image-list';
import { Chosen, SelectionSummary } from './selection-summary';

const BIG_CHANGE = 100;

type GridEdit =
	| { kind: 'tagged'; libraryId: string; tagId: number; ids: number[]; created: boolean }
	| { kind: 'untagged'; libraryId: string; tagId: number; ids: number[] }
	| { kind: 'changed'; libraryId: string; before: ImagesBefore[] }
	| { kind: 'deleted'; libraryId: string; ids: number[] };

function changedIds(before: readonly ImagesBefore[]): number[] {
	return before.flatMap((images) => images.ids);
}

function tagIn(selected: SelectedImages, tagId: number | null): SelectedTag | undefined {
	return selected.tags.find((tag) => tag.id === tagId);
}

@Injectable({ providedIn: 'root' })
export class GridHistory {
	private libraryId: string | null = null;
	private readonly edits: GridEdit[] = [];

	constructor() {
		const libraries = inject(LibrariesService);
		effect(() => {
			const opened = libraries.openId();
			untracked(() => {
				if (opened === null || opened === this.libraryId) return;
				this.libraryId = opened;
				this.edits.length = 0;
			});
		});
	}

	push(edit: GridEdit): void {
		if (edit.libraryId === this.libraryId) this.edits.push(edit);
	}

	pop(): GridEdit | undefined {
		return this.edits.pop();
	}
}

@Injectable()
export class GridEdits {
	private readonly list = inject(ImageList);
	private readonly summary = inject(SelectionSummary);
	private readonly service = inject(ImagesService);
	private readonly sets = inject(SetsService);
	private readonly tags = inject(TagsService);
	private readonly locale = inject(LOCALE_ID);
	private readonly confirm = injectConfirmBigChange();
	private readonly deleteImages = injectDeleteImages();

	private readonly history = inject(GridHistory);
	private queue: Promise<unknown> = Promise.resolve();

	readonly acting = signal(false);
	readonly error = signal<string | null>(null);
	private readonly pendingRating = signal<Rating | null>(null);

	readonly rating = computed<Rating | null>(() => {
		const pending = this.pendingRating();
		if (pending !== null) return pending;
		const ratings = this.summary.selected()?.ratings ?? [];
		return ratings.length === 1 ? ratings[0].rating : null;
	});

	addTag(typed: string): Promise<void> {
		return this.act(async ({ libraryId, choice, selected }) => {
			let tag: string | number = typed;
			if (selected.count > BIG_CHANGE) {
				const resolved = await this.tags.resolve(libraryId, typed);
				const had = tagIn(selected, resolved.id)?.count ?? 0;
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
			const confirmed = await this.confirmed(selected.count - (tagIn(selected, tag.id)?.count ?? 0), (images) => ({
				title: `Add ${tag.name} to ${images}?`,
				description: 'Ctrl+Z takes it off them again.',
				confirm: 'Add',
			}));
			if (confirmed) await this.tagged(libraryId, choice, tag.id);
		});
	}

	removeTag(tag: SelectedTag): Promise<void> {
		return this.act(async ({ libraryId, choice, selected }) => {
			const now = tagIn(selected, tag.id);
			if (!now?.removable) return;
			const kept = now.count - now.removable;
			const confirmed = await this.confirmed(now.given, () => ({
				title: `Remove ${tag.name} from ${count(now.removable, this.locale, 'image')}?`,
				description: `${kept > 0 ? `It stays on ${count(kept, this.locale, 'image')} where another tag implies it. ` : ''}Ctrl+Z puts it back.`,
				confirm: 'Remove',
			}));
			if (!confirmed) return;
			const { ids } = await this.service.untagMany(libraryId, choice, tag.id);
			if (ids.length > 0) this.remember({ kind: 'untagged', libraryId, tagId: tag.id, ids });
		});
	}

	toggleRating(pressed: Rating): Promise<void> {
		const rating = pressed === this.rating() ? 'unrated' : pressed;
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
			if (before.length > 0) this.remember({ kind: 'changed', libraryId, before });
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
			if (before.length > 0) this.remember({ kind: 'changed', libraryId, before });
		});
	}

	makeSet(): Promise<void> {
		return this.act(async ({ libraryId, choice }) => {
			let makeChoice: MakeSetChoice = choice;
			if ('matching' in choice) {
				const query = this.list.query();
				makeChoice = {
					matching: { ...choice.matching, sort: query.sort, seed: orderOf(query) === 'random' ? query.seed : undefined },
					through: choice.through,
				};
			}
			const set = await this.sets.make(libraryId, makeChoice);
			if (this.list.everything() !== null && this.list.more()) {
				await this.list.refreshInPlace();
			} else {
				this.list.foldedIntoSet(set);
			}
		});
	}

	removeFromSet(): Promise<void> {
		return this.act(async ({ libraryId, choice }) => {
			const removed = await this.sets.remove(libraryId, choice);
			if (this.list.everything() !== null && this.list.more()) {
				await this.list.refreshInPlace();
			} else {
				this.list.unfoldedFromSets(removed.images, removed.endedSets);
			}
		});
	}

	delete(): Promise<void> {
		return this.act(async ({ libraryId, choice, selected }) => {
			const one = selected.count === 1 && 'ids' in choice ? this.list.images().find((image) => image.id === choice.ids[0]) : undefined;
			const result = await this.deleteImages({ count: selected.count, files: selected.files, name: one?.fileName ?? null }, () =>
				this.service.deleteMany(libraryId, choice),
			);
			if (result === undefined || this.list.libraryId() !== libraryId) return;
			if ('error' in result) {
				this.error.set(result.error);
				await this.list.reload();
				return;
			}
			const { ids, warning, endedSets } = result.deleted;
			this.list.removed(ids, endedSets);
			this.list.clearSelection();
			if (ids.length > 0) this.remember({ kind: 'deleted', libraryId, ids });
			if (warning) this.error.set(warning);
		});
	}

	undo(): Promise<void> {
		return this.run(async () => {
			const edit = this.history.pop();
			if (!edit) return;
			try {
				await this.revert(edit);
			} catch (error) {
				if (!isNotFound(error)) this.remember(edit);
				throw error;
			}
		});
	}

	private async revert(edit: GridEdit): Promise<void> {
		const here = edit.libraryId === this.list.libraryId();
		switch (edit.kind) {
			case 'tagged':
				await this.service.untagMany(edit.libraryId, { ids: edit.ids }, edit.tagId, edit.created);
				if (here && this.list.query().search !== '') await this.searchedAgain(edit.ids);
				return;
			case 'untagged':
				await this.service.tagMany(edit.libraryId, { ids: edit.ids }, edit.tagId);
				if (here && this.list.query().search !== '') await this.searchedAgain(edit.ids);
				return;
			case 'changed': {
				for (const before of edit.before) {
					const change: ImagesChange = {};
					if (before.archived !== null) change.archived = before.archived;
					if (before.rating !== null) change.rating = before.rating;
					await this.service.change(edit.libraryId, { ids: before.ids }, change);
					if (here && before.archived !== null) this.list.archived(before.ids, before.archived);
					if (here && before.rating !== null) this.list.rated(before.ids, before.rating);
				}
				const query = this.list.query();
				const filtered = edit.before.some((before) => before.archived !== null) && (query.show !== 'all' || query.search !== '');
				const searched = edit.before.some((before) => before.rating !== null) && (query.search !== '' || query.safe);
				if (here && (filtered || searched)) await this.searchedAgain(changedIds(edit.before));
				return;
			}
			case 'deleted': {
				const { warning } = await this.service.restore(edit.libraryId, edit.ids);
				if (here) await this.list.refresh();
				if (warning) this.error.set(warning);
				return;
			}
		}
	}

	private async searchedAgain(ids: readonly number[]): Promise<void> {
		await this.list.refresh();
		if (this.list.everything() === null) this.list.deselectHidden(ids);
	}

	private async tagged(libraryId: string, choice: ImageChoice, tag: string | number): Promise<void> {
		const { tagId, ids, created } = await this.service.tagMany(libraryId, choice, tag);
		if (ids.length > 0) this.remember({ kind: 'tagged', libraryId, tagId, ids, created });
	}

	private remember(edit: GridEdit): void {
		if (edit.libraryId === this.list.libraryId()) this.history.push(edit);
	}

	private async confirmed(touching: number, change: (images: string) => BigChange): Promise<boolean> {
		return touching <= BIG_CHANGE || this.confirm(change(count(touching, this.locale, 'image')));
	}

	private act(task: (chosen: Chosen) => Promise<void>): Promise<void> {
		return this.run(async () => {
			const chosen = await this.summary.current();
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
				this.summary.reload();
				await this.summary.current().catch(() => null);
				this.pendingRating.set(null);
				this.acting.set(false);
			}
		});
		this.queue = next;
		return next;
	}
}
