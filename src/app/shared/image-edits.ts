import { HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { inject, signal, WritableSignal } from '@angular/core';
import { ImageDetails, Rating } from '@app/models/library-image';
import { ImageTag } from '@app/models/tag';
import { ImageList } from '@app/pages/library/image-list';
import { ImagesService } from '@app/services/images.service';
import { apiErrorMessage } from '@app/shared/api';

type Edit =
	| { kind: 'tagged'; imageId: number; tagId: number }
	| { kind: 'untagged'; imageId: number; tagId: number }
	| { kind: 'rated'; imageId: number; rating: Rating }
	| { kind: 'archived'; imageId: number; archived: boolean }
	| { kind: 'deleted'; imageId: number }
	| { kind: 'copied'; imageId: number; edits: Edit[] }
	| { kind: 'bucketed'; imageId: number; tagId: number; edits: Edit[] };

export interface Undone {
	kind: Edit['kind'];
	imageId: number;
	bucketTagId?: number;
	warning?: string;
}

interface Change {
	tags?: ImageTag[];
	rating?: Rating;
	archived?: boolean;
}

function gone(error: unknown): boolean {
	return error instanceof HttpErrorResponse && error.status === HttpStatusCode.NotFound;
}

export class ImageEdits {
	private readonly history: Edit[] = [];
	private readonly added = new Map<number, number[]>();
	private queue: Promise<unknown> = Promise.resolve();

	readonly error = signal<string | null>(null);

	constructor(
		private readonly service: ImagesService,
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
		const added = at ? (this.added.get(at.image.id) ?? []) : [];
		for (let i = added.length - 1; i >= 0; i--) {
			const tag = at?.tags.find((candidate) => candidate.id === added[i] && candidate.source !== null);
			if (tag) return this.untag(tag);
		}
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

	async rate(rating: Rating, toggles = false): Promise<void> {
		const at = this.details();
		if (!at) return;
		await this.run(async () => {
			const previous = this.shown(at).image.rating;
			const next = toggles && rating === previous ? 'unrated' : rating;
			if (next === previous) return;
			await this.rated(at.image.id, next);
			this.history.push({ kind: 'rated', imageId: at.image.id, rating: previous });
			this.apply(at.image.id, { rating: next });
		});
	}

	async archive(): Promise<boolean> {
		const at = this.details();
		if (!at) return false;
		const archived = await this.run(async () => {
			const previous = this.shown(at).image.archived;
			if (!previous) await this.archived(at.image.id, true);
			this.history.push({ kind: 'archived', imageId: at.image.id, archived: previous });
			this.apply(at.image.id, { archived: true });
			return true;
		});
		return archived ?? false;
	}

	async delete(): Promise<boolean> {
		const at = this.details();
		if (!at) return false;
		const deleted = await this.run(async () => {
			await this.service.delete(this.libraryId(), [at.image.id]);
			this.list?.removed([at.image.id]);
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
					const added = await this.unlessGone(this.service.addTag(this.libraryId(), imageId, tag.id));
					if (!added) continue;
					const edit = this.remembered(imageId, added.tagId, tags);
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
				if (!tags.some((tag) => tag.id === tagId && tag.source !== null)) {
					const added = await this.service.addTag(this.libraryId(), imageId, tagId);
					const edit = this.remembered(imageId, added.tagId, tags);
					if (edit) edits.push(edit);
					this.apply(imageId, { tags: added.tags });
				}
				if (archive) {
					const previous = this.shown(at).image.archived;
					if (!previous) await this.archived(imageId, true);
					edits.push({ kind: 'archived', imageId, archived: previous });
					this.apply(imageId, { archived: true });
				}
			} catch (error) {
				this.history.push(...edits);
				throw error;
			}
			this.history.push({ kind: 'bucketed', imageId, tagId, edits });
			return true;
		});
		return bucketed ?? false;
	}

	settled(): Promise<void> {
		return this.queue.then(() => undefined);
	}

	undo(): Promise<Undone | undefined> {
		return this.run(async () => {
			const edit = this.history.pop();
			if (!edit) return undefined;
			try {
				const warning = await this.revert(edit);
				return { kind: edit.kind, imageId: edit.imageId, bucketTagId: edit.kind === 'bucketed' ? edit.tagId : undefined, warning };
			} catch (error) {
				if (!gone(error)) this.history.push(edit);
				throw error;
			}
		});
	}

	private async revert(edit: Edit): Promise<string | undefined> {
		switch (edit.kind) {
			case 'tagged':
				this.forget(edit.imageId, edit.tagId);
				this.apply(edit.imageId, { tags: (await this.service.removeTag(this.libraryId(), edit.imageId, edit.tagId)).tags });
				return undefined;
			case 'untagged':
				this.apply(edit.imageId, { tags: (await this.service.addTag(this.libraryId(), edit.imageId, edit.tagId)).tags });
				return undefined;
			case 'rated':
				await this.rated(edit.imageId, edit.rating);
				this.apply(edit.imageId, { rating: edit.rating });
				return undefined;
			case 'archived':
				if (!edit.archived) await this.archived(edit.imageId, false);
				this.apply(edit.imageId, { archived: edit.archived });
				return undefined;
			case 'deleted':
				return (await this.service.restore(this.libraryId(), [edit.imageId])).warning ?? undefined;
			case 'copied':
			case 'bucketed':
				for (const part of [...edit.edits].reverse()) await this.revert(part);
				return undefined;
		}
	}

	private async tagged(imageId: number, tag: string | number, had: readonly ImageTag[]): Promise<ImageTag | undefined> {
		const result = await this.service.addTag(this.libraryId(), imageId, tag);
		const edit = this.remembered(imageId, result.tagId, had);
		if (edit) this.history.push(edit);
		this.apply(imageId, { tags: result.tags });
		return result.tags.find((added) => added.id === result.tagId);
	}

	private async untagged(imageId: number, tag: ImageTag): Promise<void> {
		const result = await this.service.removeTag(this.libraryId(), imageId, tag.id);
		if (tag.source !== null) this.history.push({ kind: 'untagged', imageId, tagId: tag.id });
		this.forget(imageId, tag.id);
		this.apply(imageId, { tags: result.tags });
	}

	private remembered(imageId: number, tagId: number, had: readonly ImageTag[]): Edit | undefined {
		if (had.some((tag) => tag.id === tagId && tag.source !== null)) return undefined;
		this.added.set(imageId, [...(this.added.get(imageId) ?? []), tagId]);
		return { kind: 'tagged', imageId, tagId };
	}

	private async unlessGone<T>(request: Promise<T>): Promise<T | undefined> {
		try {
			return await request;
		} catch (error) {
			if (gone(error)) return undefined;
			throw error;
		}
	}

	private shown(at: ImageDetails): ImageDetails {
		const details = this.details();
		return details?.image.id === at.image.id ? details : at;
	}

	private apply(imageId: number, change: Change): void {
		this.details.update((details) =>
			details?.image.id === imageId
				? {
						...details,
						tags: change.tags ?? details.tags,
						image: {
							...details.image,
							rating: change.rating ?? details.image.rating,
							archived: change.archived ?? details.image.archived,
						},
					}
				: details,
		);
	}

	private rated(imageId: number, rating: Rating): Promise<void> {
		return this.list ? this.list.rate([imageId], rating) : this.service.rate(this.libraryId(), [imageId], rating);
	}

	private archived(imageId: number, archived: boolean): Promise<void> {
		return this.list ? this.list.archive([imageId], archived) : this.service.archive(this.libraryId(), [imageId], archived);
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
	return new ImageEdits(inject(ImagesService), inject(ImageList, { optional: true }), libraryId, details);
}
