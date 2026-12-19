import { inject, Injectable, signal } from '@angular/core';
import { Rating } from '@app/models/library-image';
import { ImageTag } from '@app/models/tag';
import { ImageList } from '@app/pages/library/image-list';
import { ImagesService } from '@app/services/images.service';
import { apiErrorMessage } from '@app/shared/api';

type Edit =
	| { kind: 'tagged'; imageId: number; tagId: number }
	| { kind: 'untagged'; imageId: number; name: string }
	| { kind: 'rated'; imageId: number; rating: Rating }
	| { kind: 'archived'; imageId: number; archived: boolean }
	| { kind: 'deleted'; imageId: number }
	| { kind: 'copied'; imageId: number; edits: Edit[] };

export interface EditResult {
	imageId: number;
	tagId?: number;
	tags?: ImageTag[];
	rating?: Rating;
	archived?: boolean;
	deleted?: boolean;
	restored?: boolean;
}

export interface Copied {
	tags: readonly ImageTag[];
	rating: Rating;
}

@Injectable()
export class ImageEdits {
	private readonly service = inject(ImagesService);
	private readonly list = inject(ImageList, { optional: true });
	private readonly history: Edit[] = [];
	private readonly added = new Map<number, number[]>();
	private queue: Promise<unknown> = Promise.resolve();

	readonly error = signal<string | null>(null);

	tag(libraryId: string, imageId: number, tag: string | number, current: () => readonly ImageTag[]): Promise<EditResult | undefined> {
		return this.run(async () => {
			const result = await this.service.addTag(libraryId, imageId, tag);
			const edit = this.tagged(imageId, result.tagId, current());
			if (edit) this.history.push(edit);
			return { imageId, tagId: result.tagId, tags: result.tags };
		});
	}

	untag(libraryId: string, imageId: number, tag: ImageTag): Promise<EditResult | undefined> {
		return this.run(async () => {
			const result = await this.service.removeTag(libraryId, imageId, tag.id);
			if (tag.source !== null) this.history.push({ kind: 'untagged', imageId, name: tag.name });
			this.forget(imageId, tag.id);
			return { imageId, tags: result.tags };
		});
	}

	lastAdded(imageId: number, current: readonly ImageTag[]): ImageTag | undefined {
		const added = this.added.get(imageId) ?? [];
		for (let i = added.length - 1; i >= 0; i--) {
			const tag = current.find((candidate) => candidate.id === added[i] && candidate.source !== null);
			if (tag) return tag;
		}
		return undefined;
	}

	rate(libraryId: string, imageId: number, rating: Rating, current: () => Rating, toggles = false): Promise<EditResult | undefined> {
		return this.run(async () => {
			const previous = current();
			const next = toggles && rating === previous ? 'unrated' : rating;
			if (next === previous) return undefined;
			await this.rated(libraryId, imageId, next);
			this.history.push({ kind: 'rated', imageId, rating: previous });
			return { imageId, rating: next };
		});
	}

	archive(libraryId: string, imageId: number, current: () => boolean): Promise<EditResult | undefined> {
		return this.run(async () => {
			const previous = current();
			if (!previous) await this.archived(libraryId, imageId, true);
			this.history.push({ kind: 'archived', imageId, archived: previous });
			return { imageId, archived: true };
		});
	}

	delete(libraryId: string, imageId: number): Promise<EditResult | undefined> {
		return this.run(async () => {
			await this.service.delete(libraryId, [imageId]);
			this.list?.removed([imageId]);
			this.history.push({ kind: 'deleted', imageId });
			return { imageId, deleted: true };
		});
	}

	copy(libraryId: string, imageId: number, from: Copied, ratings: boolean, current: () => Copied): Promise<EditResult | undefined> {
		return this.run(async () => {
			const copied: Edit = { kind: 'copied', imageId, edits: [] };
			const result: EditResult = { imageId };
			try {
				for (const tag of from.tags.filter((tag) => tag.source !== null)) {
					const tags = result.tags ?? current().tags;
					if (tags.some((had) => had.id === tag.id && had.source !== null)) continue;
					const added = await this.service.addTag(libraryId, imageId, tag.id);
					const edit = this.tagged(imageId, added.tagId, tags);
					if (edit) copied.edits.push(edit);
					result.tags = added.tags;
				}
				const previous = current().rating;
				if (ratings && from.rating !== 'unrated' && from.rating !== previous) {
					await this.rated(libraryId, imageId, from.rating);
					copied.edits.push({ kind: 'rated', imageId, rating: previous });
					result.rating = from.rating;
				}
			} finally {
				if (copied.edits.length > 0) this.history.push(copied);
			}
			return result;
		});
	}

	undo(libraryId: string): Promise<EditResult | undefined> {
		return this.run(async () => {
			const edit = this.history.pop();
			if (!edit) return undefined;
			try {
				return await this.revert(libraryId, edit);
			} catch (error) {
				this.history.push(edit);
				throw error;
			}
		});
	}

	private async revert(libraryId: string, edit: Edit): Promise<EditResult> {
		switch (edit.kind) {
			case 'tagged':
				this.forget(edit.imageId, edit.tagId);
				return { imageId: edit.imageId, tags: (await this.service.removeTag(libraryId, edit.imageId, edit.tagId)).tags };
			case 'untagged':
				return { imageId: edit.imageId, tags: (await this.service.addTag(libraryId, edit.imageId, edit.name)).tags };
			case 'rated':
				await this.rated(libraryId, edit.imageId, edit.rating);
				return { imageId: edit.imageId, rating: edit.rating };
			case 'archived':
				if (!edit.archived) await this.archived(libraryId, edit.imageId, false);
				return { imageId: edit.imageId, archived: edit.archived };
			case 'deleted':
				await this.service.restore(libraryId, [edit.imageId]);
				return { imageId: edit.imageId, restored: true };
			case 'copied': {
				const result: EditResult = { imageId: edit.imageId };
				for (const part of [...edit.edits].reverse()) Object.assign(result, await this.revert(libraryId, part));
				return result;
			}
		}
	}

	private tagged(imageId: number, tagId: number, had: readonly ImageTag[]): Edit | undefined {
		if (had.some((tag) => tag.id === tagId && tag.source !== null)) return undefined;
		this.added.set(imageId, [...(this.added.get(imageId) ?? []), tagId]);
		return { kind: 'tagged', imageId, tagId };
	}

	private rated(libraryId: string, imageId: number, rating: Rating): Promise<void> {
		return this.list ? this.list.rate([imageId], rating) : this.service.rate(libraryId, [imageId], rating);
	}

	private archived(libraryId: string, imageId: number, archived: boolean): Promise<void> {
		return this.list ? this.list.archive([imageId], archived) : this.service.archive(libraryId, [imageId], archived);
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
