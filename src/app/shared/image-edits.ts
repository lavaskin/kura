import { inject, signal, WritableSignal } from '@angular/core';
import { ImageDetails, Rating } from '@app/models/library-image';
import { ImageSuggestions, SuggestionChoice, UndoSuggestions } from '@app/models/suggestion';
import { ImageTag, ImageTags } from '@app/models/tag';
import { ImageList } from '@app/pages/library/image-list';
import { ImagesService } from '@app/services/images.service';
import { SuggestionsService } from '@app/services/suggestions.service';
import { TagsService } from '@app/services/tags.service';
import { apiErrorMessage, isNotFound, unlessNotFound } from '@app/shared/api';
import { everySuggestion, existingSuggestions, waitingSuggestions } from '@app/shared/suggestions';
import { comesOff } from '@app/shared/tags';

type AcceptedEdit = { kind: 'accepted'; imageId: number; undo: UndoSuggestions };

type TaggedEdit = { kind: 'tagged'; imageId: number; tagId: number; created: boolean };

type Edit =
	| TaggedEdit
	| { kind: 'untagged'; imageId: number; tagId: number; addedIndex: number }
	| { kind: 'rated'; imageId: number; rating: Rating }
	| { kind: 'archived'; imageId: number; archived: boolean }
	| { kind: 'deleted'; imageId: number }
	| { kind: 'sourced'; imageId: number; source: string | null }
	| { kind: 'copied'; imageId: number; edits: Edit[] }
	| AcceptedEdit
	| { kind: 'aliased'; imageId: number; tagId: number; alias: string; accepted: AcceptedEdit | null }
	| { kind: 'dismissed'; imageId: number; choice: SuggestionChoice }
	| { kind: 'bucketed'; imageId: number; tagId: number; edits: Edit[] };

export interface Undone {
	kind: Edit['kind'];
	imageId: number;
	bucketTagId?: number;
	deletedTagId?: number;
	warning?: string;
}

export interface ImageChange {
	tags?: ImageTag[];
	suggestions?: ImageSuggestions;
	rating?: Rating;
	archived?: boolean;
	source?: string | null;
}

export function changed(details: ImageDetails, change: ImageChange): ImageDetails {
	const rating = change.rating ?? details.image.rating;
	const archived = change.archived ?? details.image.archived;
	const set = details.set && {
		...details.set,
		images: details.set.images.map((image) => (image.id === details.image.id ? { ...image, rating, archived } : image)),
	};
	const suggestions = change.suggestions ?? details.suggestions;
	const source = change.source === undefined ? details.source : change.source;
	return { ...details, tags: change.tags ?? details.tags, suggestions, source, image: { ...details.image, rating, archived }, set };
}

export class ImageEdits {
	private readonly history: Edit[] = [];
	private readonly added = new Map<number, number[]>();
	private readonly landed = new Map<number, ImageChange>();
	private queue: Promise<unknown> = Promise.resolve();

	readonly error = signal<string | null>(null);

	constructor(
		private readonly service: ImagesService,
		private readonly suggestions: SuggestionsService,
		private readonly tags: TagsService,
		private readonly list: ImageList | null,
		private readonly libraryId: () => string,
		private readonly details: WritableSignal<ImageDetails | null>,
	) {}

	async tag(tag: string | number): Promise<ImageTag | undefined> {
		const at = this.details();
		if (!at) return undefined;
		return this.run(() => this.tagged(at.image.id, tag, this.shown(at).tags));
	}

	async untag(tag: ImageTag): Promise<void> {
		const at = this.details();
		if (at) await this.run(() => this.untagged(at.image.id, tag));
	}

	async untagLast(): Promise<void> {
		const at = this.details();
		if (!at) return;
		await this.run(async () => {
			const { tags } = this.shown(at);
			for (const tagId of [...(this.added.get(at.image.id) ?? [])].reverse()) {
				const tag = tags.find((candidate) => candidate.id === tagId && comesOff(candidate));
				if (tag) return this.untagged(at.image.id, tag);
			}
		});
	}

	async toggle(tagId: number): Promise<void> {
		const at = this.details();
		if (!at) return;
		await this.run(async () => {
			const tags = this.shown(at).tags;
			const given = tags.find((tag) => tag.id === tagId && tag.source !== null);
			await (given ? this.untagged(at.image.id, given) : this.tagged(at.image.id, tagId, tags));
		});
	}

	async toggleRating(rating: Rating): Promise<void> {
		const at = this.details();
		if (!at) return;
		await this.run(async () => {
			const previous = this.shown(at).image.rating;
			const next = rating === previous ? 'unrated' : rating;
			await this.rated(at.image.id, next);
			this.history.push({ kind: 'rated', imageId: at.image.id, rating: previous });
			this.apply(at.image.id, { rating: next });
		});
	}

	async setSource(source: string | null): Promise<string | null> {
		const at = this.details();
		if (!at) return null;
		const imageId = at.image.id;
		const refusal = await this.run(async () => {
			const previous = this.shown(at).source;
			try {
				const saved = await this.service.setSource(this.libraryId(), imageId, source);
				if (saved !== previous) this.history.push({ kind: 'sourced', imageId, source: previous });
				this.apply(imageId, { source: saved });
				return null;
			} catch (error) {
				return apiErrorMessage(error);
			}
		});
		return refusal ?? null;
	}

	async archive(): Promise<boolean> {
		const at = this.details();
		if (!at) return false;
		const archived = await this.run(async () => {
			this.history.push(await this.archiving(at));
			return true;
		});
		return archived ?? false;
	}

	async delete(): Promise<boolean> {
		const at = this.details();
		if (!at) return false;
		const deleted = await this.run(async () => {
			const { endedSets } = await this.service.delete(this.libraryId(), [at.image.id]);
			this.list?.removed([at.image.id], endedSets);
			this.history.push({ kind: 'deleted', imageId: at.image.id });
			return true;
		});
		return deleted ?? false;
	}

	async copy(from: ImageDetails, ratings: boolean): Promise<void> {
		const at = this.details();
		if (!at) return;
		const imageId = at.image.id;
		await this.run(async () => {
			const copied: Edit = { kind: 'copied', imageId, edits: [] };
			let tags = this.shown(at).tags;
			try {
				for (const tag of from.tags.filter((tag) => tag.source !== null)) {
					if (tags.some((had) => had.id === tag.id && had.source !== null)) continue;
					const added = await unlessNotFound(this.service.addTag(this.libraryId(), imageId, tag.id));
					if (!added) continue;
					const edit = this.remembered(imageId, added, tags);
					if (edit) copied.edits.push(edit);
					tags = added.tags;
					this.apply(imageId, { tags });
				}
				const previous = this.shown(at).image.rating;
				const { rating } = from.image;
				if (ratings && rating !== 'unrated' && rating !== previous) {
					await this.rated(imageId, rating);
					copied.edits.push({ kind: 'rated', imageId, rating: previous });
					this.apply(imageId, { rating });
				}
			} finally {
				if (copied.edits.length > 0) this.history.push(copied);
			}
		});
	}

	async bucket(tagId: number, archive: boolean): Promise<boolean> {
		const at = this.details();
		if (!at) return false;
		const imageId = at.image.id;
		const bucketed = await this.run(async () => {
			const edits: Edit[] = [];
			try {
				const tags = this.shown(at).tags;
				const added = await this.service.addTag(this.libraryId(), imageId, tagId);
				const edit = this.remembered(imageId, added, tags);
				if (edit) edits.push(edit);
				this.apply(imageId, { tags: added.tags });
				if (archive) edits.push(await this.archiving(at));
			} catch (error) {
				this.history.push(...edits);
				throw error;
			}
			this.history.push({ kind: 'bucketed', imageId, tagId, edits });
			return true;
		});
		return bucketed ?? false;
	}

	accept(choice?: SuggestionChoice): Promise<void> {
		return this.acceptFrom((waiting) => choice ?? everySuggestion(waiting));
	}

	acceptExisting(): Promise<void> {
		return this.acceptFrom(existingSuggestions);
	}

	async acceptAs(suggestionId: number, alias: string, typed: string): Promise<boolean> {
		const at = this.details();
		if (!at) return false;
		const imageId = at.image.id;
		const accepted = await this.run(async () => {
			const tag = await this.tags.resolve(this.libraryId(), typed);
			if (tag.id === null) {
				this.error.set(`Couldn't find a tag called ${tag.name}.`);
				return false;
			}
			await this.tags.addAlias(this.libraryId(), tag.id, alias);
			const aliased: Edit = { kind: 'aliased', imageId, tagId: tag.id, alias, accepted: null };
			this.history.push(aliased);
			aliased.accepted = await this.accepted(at, { suggestions: [suggestionId], rating: false });
			return true;
		});
		return accepted ?? false;
	}

	async dismiss(choice: SuggestionChoice): Promise<void> {
		const at = this.details();
		if (!at) return;
		const imageId = at.image.id;
		await this.run(async () => {
			this.apply(imageId, { suggestions: await this.suggestions.dismiss(this.libraryId(), imageId, choice, true) });
			this.history.push({ kind: 'dismissed', imageId, choice });
		});
	}

	landedOn(imageId: number): ImageChange | undefined {
		return this.landed.get(imageId);
	}

	settled(): Promise<void> {
		return this.queue.then(() => undefined);
	}

	undo(): Promise<Undone | undefined> {
		return this.run(async () => {
			const edit = this.history.pop();
			if (!edit) return undefined;
			try {
				const reverted = await this.revert(edit);
				return { kind: edit.kind, imageId: edit.imageId, bucketTagId: edit.kind === 'bucketed' ? edit.tagId : undefined, ...reverted };
			} catch (error) {
				if (!isNotFound(error)) this.history.push(edit);
				throw error;
			}
		});
	}

	private async revert(edit: Edit): Promise<Pick<Undone, 'deletedTagId' | 'warning'>> {
		switch (edit.kind) {
			case 'tagged':
				return this.undoTagged(edit);
			case 'untagged':
				this.apply(edit.imageId, { tags: (await this.service.addTag(this.libraryId(), edit.imageId, edit.tagId)).tags });
				if (edit.addedIndex >= 0) this.readd(edit.imageId, edit.tagId, edit.addedIndex);
				return {};
			case 'rated':
				await this.rated(edit.imageId, edit.rating);
				this.apply(edit.imageId, { rating: edit.rating });
				return {};
			case 'archived':
				if (!edit.archived) await this.archived(edit.imageId, false);
				this.apply(edit.imageId, { archived: edit.archived });
				return {};
			case 'sourced':
				this.apply(edit.imageId, { source: await this.service.setSource(this.libraryId(), edit.imageId, edit.source) });
				return {};
			case 'deleted':
				return { warning: (await this.service.restore(this.libraryId(), [edit.imageId])).warning ?? undefined };
			case 'dismissed':
				this.apply(edit.imageId, { suggestions: await this.suggestions.dismiss(this.libraryId(), edit.imageId, edit.choice, false) });
				return {};
			case 'accepted': {
				const result = await this.suggestions.undo(this.libraryId(), edit.imageId, edit.undo);
				for (const tagId of edit.undo.given) this.forget(edit.imageId, tagId);
				if (edit.undo.rating !== null) this.list?.changedInViewer([edit.imageId], { rating: result.rating });
				this.apply(edit.imageId, { tags: result.tags, rating: result.rating, suggestions: result.suggestions });
				return {};
			}
			case 'aliased':
				if (edit.accepted) await this.revert(edit.accepted);
				await this.tags.removeAlias(this.libraryId(), edit.tagId, edit.alias);
				this.apply(edit.imageId, {
					suggestions: await this.suggestions.ofImage(this.libraryId(), edit.imageId),
				});
				return {};
			case 'copied':
			case 'bucketed':
				for (const part of [...edit.edits].reverse()) await this.revert(part);
				return {};
		}
	}

	private async undoTagged({ imageId, tagId, created }: TaggedEdit): Promise<Pick<Undone, 'deletedTagId'>> {
		this.forget(imageId, tagId);
		const { tags, deleted } = await this.service.removeTag(this.libraryId(), imageId, tagId, created);
		this.apply(imageId, { tags });
		if (!deleted) return {};
		await this.refreshSuggestions(imageId);
		return { deletedTagId: tagId };
	}

	private async refreshSuggestions(imageId: number): Promise<void> {
		const details = this.details();
		const suggestions = details?.image.id === imageId ? details.suggestions : this.landed.get(imageId)?.suggestions;
		if (!suggestions?.tags.length) return;
		const fresh = await this.suggestions.ofImage(this.libraryId(), imageId).catch(() => null);
		if (fresh) this.apply(imageId, { suggestions: fresh });
	}

	private async acceptFrom(choose: (waiting: ImageSuggestions) => SuggestionChoice): Promise<void> {
		const at = this.details();
		if (!at) return;
		await this.run(async () => {
			const choice = choose(waitingSuggestions(this.shown(at)));
			if (choice.suggestions.length === 0 && !choice.rating) return;
			const edit = await this.accepted(at, choice);
			if (edit) this.history.push(edit);
		});
	}

	private async accepted(at: ImageDetails, choice: SuggestionChoice): Promise<AcceptedEdit | null> {
		const imageId = at.image.id;
		const previous = this.shown(at).image.rating;
		const result = await this.suggestions.accept(this.libraryId(), imageId, choice);
		this.added.set(imageId, [...(this.added.get(imageId) ?? []), ...result.given]);
		const rating = result.rating !== previous ? previous : null;
		if (rating !== null) this.list?.changedInViewer([imageId], { rating: result.rating });
		this.apply(imageId, { tags: result.tags, rating: result.rating, suggestions: result.suggestions });
		return result.given.length > 0 || rating !== null
			? { kind: 'accepted', imageId, undo: { given: result.given, created: result.created, rating } }
			: null;
	}

	private async archiving(at: ImageDetails): Promise<Edit> {
		const imageId = at.image.id;
		const previous = this.shown(at).image.archived;
		if (!previous) await this.archived(imageId, true);
		this.apply(imageId, { archived: true });
		return { kind: 'archived', imageId, archived: previous };
	}

	private async tagged(imageId: number, tag: string | number, had: readonly ImageTag[]): Promise<ImageTag | undefined> {
		const result = await this.service.addTag(this.libraryId(), imageId, tag);
		const edit = this.remembered(imageId, result, had);
		if (edit) this.history.push(edit);
		this.apply(imageId, { tags: result.tags });
		return result.tags.find((added) => added.id === result.tagId);
	}

	private async untagged(imageId: number, tag: ImageTag): Promise<void> {
		const result = await this.service.removeTag(this.libraryId(), imageId, tag.id);
		const addedIndex = this.added.get(imageId)?.indexOf(tag.id) ?? -1;
		if (tag.source !== null) this.history.push({ kind: 'untagged', imageId, tagId: tag.id, addedIndex });
		this.forget(imageId, tag.id);
		this.apply(imageId, { tags: result.tags });
	}

	private remembered(imageId: number, { tagId, created }: ImageTags, had: readonly ImageTag[]): Edit | undefined {
		if (had.some((tag) => tag.id === tagId && tag.source !== null)) return undefined;
		this.added.set(imageId, [...(this.added.get(imageId) ?? []), tagId]);
		return { kind: 'tagged', imageId, tagId, created };
	}

	private shown(at: ImageDetails): ImageDetails {
		const details = this.details();
		return details?.image.id === at.image.id ? details : changed(at, this.landed.get(at.image.id) ?? {});
	}

	private apply(imageId: number, change: ImageChange): void {
		this.landed.set(imageId, { ...this.landed.get(imageId), ...change });
		this.details.update((details) => (details?.image.id === imageId ? changed(details, change) : details));
	}

	private rated(imageId: number, rating: Rating): Promise<void> {
		return this.list ? this.list.rate([imageId], rating) : this.service.rate(this.libraryId(), [imageId], rating);
	}

	private archived(imageId: number, archived: boolean): Promise<void> {
		return this.list ? this.list.archive([imageId], archived) : this.service.archive(this.libraryId(), [imageId], archived);
	}

	private readd(imageId: number, tagId: number, index: number): void {
		const added = this.added.get(imageId) ?? [];
		this.added.set(imageId, [...added.slice(0, index), tagId, ...added.slice(index)]);
	}

	private forget(imageId: number, tagId: number): void {
		const added = this.added.get(imageId);
		if (added) this.added.set(imageId, added.filter((id) => id !== tagId));
	}

	private run<T>(task: () => Promise<T>): Promise<T | undefined> {
		const next = this.queue.then(async () => {
			this.error.set(null);
			try {
				return await task();
			} catch (error) {
				this.error.set(apiErrorMessage(error));
				return undefined;
			}
		});
		this.queue = next;
		return next;
	}
}

export function injectImageEdits(libraryId: () => string, details: WritableSignal<ImageDetails | null>): ImageEdits {
	return new ImageEdits(inject(ImagesService), inject(SuggestionsService), inject(TagsService), inject(ImageList, { optional: true }), libraryId, details);
}
